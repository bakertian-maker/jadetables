namespace GameWeb.Games.Gomoku;

/// <summary>What one line through a point would hold for a player who puts a stone there.</summary>
public enum GmShape : byte
{
    None,
    /// <summary>Two that can become an open three.</summary>
    Two,
    OpenTwo,
    /// <summary>Three that can become a four, but not an open four.</summary>
    Three,
    /// <summary>Three that can become an open four (活三).</summary>
    OpenThree,
    /// <summary>One move from five (冲四).</summary>
    Four,
    /// <summary>Two different moves make five (活四): can't be stopped.</summary>
    OpenFour,
    Five,
}

/// <summary>
/// Reads the shapes on a Gomoku board. Each of the four lines through a point is looked at four
/// points either way, as a pattern of own stones, empty points and blocked points (the other
/// player's stones or the edge). All 6,561 patterns are worked out once, from the rules alone: a
/// five is five or more in a row; a four has one point that makes five, an open four two; a three
/// can become a four (open three: an open four), and a two a three.
/// </summary>
public static class GmShapes
{
    const int Span = 4;
    internal static readonly int[] Pow3 = [1, 3, 9, 27, 81, 243, 729, 2187, 6561];
    static readonly GmShape[] Table = BuildTable();

    public static readonly (int Dr, int Dc)[] Directions = [(0, 1), (1, 0), (1, 1), (1, -1)];

    static GmShape[] BuildTable()
    {
        var table = new GmShape[Pow3[8] * 3];
        var memo = new Dictionary<int, GmShape>();
        for (int code = 0; code < table.Length; code++)
        {
            var a = Decode(code);
            if (a[Span] != 1) continue;
            table[code] = Classify(a, memo);
        }
        return table;
    }

    static int[] Decode(int code)
    {
        var a = new int[9];
        for (int i = 0; i < 9; i++) { a[i] = code % 3; code /= 3; }
        return a;
    }

    static int Encode(int[] a)
    {
        int code = 0;
        for (int i = 8; i >= 0; i--) code = code * 3 + a[i];
        return code;
    }

    /// <summary>Is there a run of five or more own stones through the middle point?</summary>
    static bool HasFive(int[] a)
    {
        int run = 1;
        for (int i = Span - 1; i >= 0 && a[i] == 1; i--) run++;
        for (int i = Span + 1; i < 9 && a[i] == 1; i++) run++;
        return run >= 5;
    }

    static GmShape Classify(int[] a, Dictionary<int, GmShape> memo)
    {
        int code = Encode(a);
        if (memo.TryGetValue(code, out var known)) return known;
        GmShape result;
        if (HasFive(a)) result = GmShape.Five;
        else
        {
            int fivePoints = 0;
            for (int e = 0; e < 9; e++)
            {
                if (a[e] != 0) continue;
                a[e] = 1;
                if (HasFive(a)) fivePoints++;
                a[e] = 0;
            }
            if (fivePoints >= 2) result = GmShape.OpenFour;
            else if (fivePoints == 1) result = GmShape.Four;
            else
            {
                // What the best next stone on this line could make.
                var best = GmShape.None;
                for (int e = 0; e < 9; e++)
                {
                    if (a[e] != 0) continue;
                    a[e] = 1;
                    var next = Classify(a, memo);
                    a[e] = 0;
                    if (next > best) best = next;
                }
                result = best switch
                {
                    GmShape.OpenFour => GmShape.OpenThree,
                    GmShape.Four => GmShape.Three,
                    GmShape.OpenThree => GmShape.OpenTwo,
                    GmShape.Three => GmShape.Two,
                    _ => GmShape.None,
                };
            }
        }
        return memo[code] = result;
    }

    /// <summary>The shape along one direction if <paramref name="stone"/> (1 or 2) is placed at (row, col).</summary>
    public static GmShape ShapeAt(ReadOnlySpan<byte> board, int row, int col, int dir, byte stone) => Table[CodeAt(board, row, col, dir, stone)];

    /// <summary>The line through a point as a number: nine places in base 3 (0 empty, 1 own, 2 blocked), the middle one own.</summary>
    internal static int CodeAt(ReadOnlySpan<byte> board, int row, int col, int dir, byte stone)
    {
        var (dr, dc) = Directions[dir];
        int code = Pow3[Span];   // the middle point: own
        for (int k = -Span; k <= Span; k++)
        {
            if (k == 0) continue;
            int r = row + dr * k, c = col + dc * k;
            int v = !GmGame.OnBoard(r, c) ? 2 : board[r * GmGame.Size + c] switch { 0 => 0, var s when s == stone => 1, _ => 2 };
            code += v * Pow3[k + Span];
        }
        return code;
    }

    internal static GmShape ShapeOf(int code) => Table[code];

    /// <summary>Each pattern's part in <see cref="ScoreOf"/>, packed so four add up in one go: fives, fours, open threes, points.</summary>
    static readonly int[] Packed = Table.Select(shape => shape switch
    {
        GmShape.Five => 1 << 28,
        GmShape.OpenFour => 2 << 24,
        GmShape.Four => (1 << 24) + FourScore,
        GmShape.OpenThree => (1 << 20) + OpenThreeScore,
        GmShape.Three => 500,
        GmShape.OpenTwo => 300,
        GmShape.Two => 40,
        _ => 0,
    }).ToArray();

    /// <summary><see cref="Score"/> from the four line patterns through a point.</summary>
    internal static int ScoreOf(ReadOnlySpan<int> codes)
    {
        int sum = Packed[codes[0]] + Packed[codes[1]] + Packed[codes[2]] + Packed[codes[3]];
        if (sum >= 1 << 28) return FiveScore;
        int fours = sum >> 24, openThrees = (sum >> 20) & 15;
        if (fours >= 2) return OpenFourScore;
        if (fours == 1 && openThrees >= 1) return FourThreeScore;
        return openThrees >= 2 ? DoubleThreeScore : sum & 0xFFFFF;
    }

    public const int FiveScore = 10_000_000;
    /// <summary>An open four, or two fours at once: wins next move unless the other player has five.</summary>
    public const int OpenFourScore = 1_000_000;
    /// <summary>A four with an open three: wins unless the reply to the four also stops the three.</summary>
    public const int FourThreeScore = 300_000;
    public const int DoubleThreeScore = 100_000;
    public const int FourScore = 6_000;
    public const int OpenThreeScore = 5_000;

    /// <summary>How good a point is for <paramref name="stone"/>: what putting a stone there would make, over all four lines.</summary>
    public static int Score(ReadOnlySpan<byte> board, int cell, byte stone)
    {
        int row = cell / GmGame.Size, col = cell % GmGame.Size;
        Span<int> codes = stackalloc int[4];
        for (int d = 0; d < 4; d++) codes[d] = CodeAt(board, row, col, d, stone);
        return ScoreOf(codes);
    }
}
