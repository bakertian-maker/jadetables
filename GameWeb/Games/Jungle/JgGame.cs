using System.Collections.Immutable;

namespace GameWeb.Games.Jungle;

/// <summary>Red goes first and starts at the bottom of the board.</summary>
public enum JgSide { Red, Blue }

/// <summary>The animals; the number is the rank.</summary>
public enum JgAnimal { Rat = 1, Cat, Dog, Wolf, Leopard, Tiger, Lion, Elephant }

public enum JgEnd { None, Den, AllCaptured, NoMoves, Resigned, Repetition, NoProgress }

public readonly record struct JgMove(int From, int To);

/// <summary>
/// The board and movement rules. Cells are numbered row by row from the top left (Blue's end).
/// Pieces are 1–8 by rank: positive Red, negative Blue, 0 empty.
/// </summary>
public static class JgRules
{
    public const int Rows = 9, Cols = 7, Cells = Rows * Cols;
    /// <summary>The most moves a side can have: 8 pieces, 4 directions.</summary>
    public const int MaxMoves = 32;
    const int Rat = (int)JgAnimal.Rat, Tiger = (int)JgAnimal.Tiger, Lion = (int)JgAnimal.Lion, Elephant = (int)JgAnimal.Elephant;

    public static int Row(int cell) => cell / Cols;
    public static int Col(int cell) => cell % Cols;
    public static int CellAt(int row, int col) => row * Cols + col;
    public static int Sign(JgSide side) => side == JgSide.Red ? 1 : -1;

    public static readonly ImmutableArray<bool> Water =
        [.. Enumerable.Range(0, Cells).Select(c => Row(c) is >= 3 and <= 5 && Col(c) is 1 or 2 or 4 or 5)];

    /// <summary>The den a side defends.</summary>
    public static int DenOf(int sign) => sign > 0 ? CellAt(8, 3) : CellAt(0, 3);

    /// <summary>Whose trap this is: 1 Red's, -1 Blue's, 0 not a trap.</summary>
    public static readonly ImmutableArray<int> TrapOf = [.. Enumerable.Range(0, Cells).Select(c => (Row(c), Col(c)) switch
    {
        (8, 2) or (8, 4) or (7, 3) => 1,
        (0, 2) or (0, 4) or (1, 3) => -1,
        _ => 0,
    })];

    /// <summary>A step from one cell: the next cell, and for a step into the river the far bank and the water between.</summary>
    readonly record struct Step(int To, int Bank, int[] Crossed);

    static readonly Step[][] Steps = [.. Enumerable.Range(0, Cells).Select(StepsFrom)];

    static Step[] StepsFrom(int cell)
    {
        var steps = new List<Step>();
        foreach (var (dr, dc) in new[] { (-1, 0), (1, 0), (0, -1), (0, 1) })
        {
            int r = Row(cell) + dr, c = Col(cell) + dc;
            if (r is < 0 or >= Rows || c is < 0 or >= Cols) continue;
            int to = CellAt(r, c);
            var crossed = new List<int>();
            while (Water[CellAt(r, c)])
            {
                crossed.Add(CellAt(r, c));
                r += dr;
                c += dc;
            }
            steps.Add(new Step(to, CellAt(r, c), [.. crossed]));
        }
        return [.. steps];
    }

    /// <summary>Can the piece on one cell take the enemy on another that it can reach?</summary>
    public static bool CanTake(ReadOnlySpan<sbyte> board, int from, int to)
    {
        int attacker = Math.Abs(board[from]), defender = Math.Abs(board[to]);
        // A rat can't attack out of the water, or into it.
        if (Water[from] != Water[to]) return false;
        // In a trap by the enemy's den a piece has no rank.
        if (TrapOf[to] == Math.Sign(board[from])) return true;
        if (attacker == Rat && defender == Elephant) return true;
        if (attacker == Elephant && defender == Rat) return false;
        return attacker >= defender;
    }

    /// <summary>Writes one side's moves and returns how many. "Forcing only" leaves captures and steps into the enemy den.</summary>
    public static int SideMoves(ReadOnlySpan<sbyte> board, int sign, Span<JgMove> moves, bool forcingOnly = false)
    {
        int n = 0, ownDen = DenOf(sign), enemyDen = DenOf(-sign);
        for (int from = 0; from < Cells; from++)
        {
            int piece = board[from] * sign;
            if (piece <= 0) continue;
            foreach (var step in Steps[from])
            {
                int to = step.To;
                if (to == ownDen) continue;
                if (Water[to] && piece != Rat)
                {
                    if (piece is not (Lion or Tiger)) continue;
                    bool blocked = false;
                    foreach (var w in step.Crossed) blocked |= board[w] != 0;   // a rat of either side is in the way
                    if (blocked) continue;
                    to = step.Bank;
                }
                int target = board[to] * sign;
                if (target > 0) continue;
                if (target < 0 ? CanTake(board, from, to) : !forcingOnly || to == enemyDen) moves[n++] = new(from, to);
            }
        }
        return n;
    }

    public static List<JgMove> SideMoves(ReadOnlySpan<sbyte> board, int sign)
    {
        Span<JgMove> buffer = stackalloc JgMove[MaxMoves];
        return [.. buffer[..SideMoves(board, sign, buffer)]];
    }

    /// <summary>The starting board: each side's animals stand the same way round from its own end.</summary>
    public static sbyte[] StartBoard() => Parse("L.....T/.D...C./R.P.W.E/......./......./......./e.w.p.r/.c...d./t.....l");

    /// <summary>Upper case Blue, lower case Red: R rat, C cat, D dog, W wolf, P leopard, T tiger, L lion, E elephant.</summary>
    internal static sbyte[] Parse(string rows) => [.. rows.Replace("/", "").Select(ch =>
    {
        int type = ".RCDWPTLE".IndexOf(char.ToUpperInvariant(ch));
        return (sbyte)(char.IsUpper(ch) ? -type : type);
    })];

    // Zobrist keys: a position's hash is the XOR of its pieces' keys, plus one for Blue to move.
    static readonly ulong[] Keys = MakeKeys();
    public static readonly ulong BlueToMove = Keys[^1];

    static ulong[] MakeKeys()
    {
        var rng = new Random(20270101);
        return [.. Enumerable.Range(0, 17 * Cells + 1).Select(_ => (ulong)rng.NextInt64(long.MinValue, long.MaxValue))];
    }

    public static ulong Key(int piece, int cell) => Keys[(piece + 8) * Cells + cell];

    public static ulong Hash(ReadOnlySpan<sbyte> board, int sign)
    {
        ulong h = sign < 0 ? BlueToMove : 0;
        for (int i = 0; i < Cells; i++)
            if (board[i] != 0) h ^= Key(board[i], i);
        return h;
    }
}

/// <summary>
/// One game of Jungle Chess (鬥獸棋): walk a piece into the enemy den, or take every enemy piece.
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class JgGame
{
    /// <summary>Half-moves without a capture before the game is drawn.</summary>
    public const int NoProgressLimit = 80;

    readonly sbyte[] _board;
    readonly List<string> _history = [];
    readonly List<int> _captured = [];
    readonly Dictionary<ulong, int> _positions = [];

    public JgGame() : this(JgRules.StartBoard(), JgSide.Red) { }

    /// <summary>Also a test hook: a game from any position.</summary>
    internal JgGame(sbyte[] board, JgSide toMove)
    {
        _board = board;
        ToMove = toMove;
        _positions[JgRules.Hash(board, JgRules.Sign(toMove))] = 1;
    }

    public ReadOnlySpan<sbyte> Board => _board;
    public JgSide ToMove { get; private set; }
    public JgSide? Winner { get; private set; }
    public JgEnd End { get; private set; }
    public bool IsOver => End != JgEnd.None;
    public JgMove? LastMove { get; private set; }
    /// <summary>Taken pieces, in order.</summary>
    public IReadOnlyList<int> Captured => _captured;
    public int MoveCount => _history.Count;
    public int SinceProgress { get; private set; }
    /// <summary>Changes on every move (used for timers and hints).</summary>
    public int Version { get; private set; }

    public static JgSide Other(JgSide side) => side == JgSide.Red ? JgSide.Blue : JgSide.Red;

    public List<JgMove> LegalMoves() => IsOver ? [] : JgRules.SideMoves(_board, JgRules.Sign(ToMove));

    public bool Play(JgSide side, JgMove move)
    {
        if (IsOver || side != ToMove || !LegalMoves().Contains(move)) return false;
        int taken = _board[move.To];
        _board[move.To] = _board[move.From];
        _board[move.From] = 0;
        _history.Add($"{Name(move.From)}{(taken != 0 ? 'x' : '-')}{Name(move.To)}");
        if (taken != 0)
        {
            _captured.Add(taken);
            _positions.Clear();   // earlier positions can't come back
            SinceProgress = 0;
        }
        else SinceProgress++;
        LastMove = move;
        Version++;
        ToMove = Other(side);

        int enemy = JgRules.Sign(ToMove);
        if (move.To == JgRules.DenOf(enemy)) Finish(side, JgEnd.Den);
        else if (!_board.Any(p => p * enemy > 0)) Finish(side, JgEnd.AllCaptured);
        else if (LegalMoves().Count == 0) Finish(side, JgEnd.NoMoves);
        else if (AddPosition() >= 3) Finish(null, JgEnd.Repetition);
        else if (SinceProgress >= NoProgressLimit) Finish(null, JgEnd.NoProgress);
        return true;
    }

    int AddPosition()
    {
        ulong key = JgRules.Hash(_board, JgRules.Sign(ToMove));
        return _positions[key] = _positions.GetValueOrDefault(key) + 1;
    }

    /// <summary>How often a position (by its hash) has come up since the last capture.</summary>
    public int TimesSeen(ulong hash) => _positions.GetValueOrDefault(hash);

    void Finish(JgSide? winner, JgEnd end)
    {
        Winner = winner;
        End = end;
    }

    public bool Resign(JgSide side)
    {
        if (IsOver) return false;
        Finish(Other(side), JgEnd.Resigned);
        Version++;
        return true;
    }

    /// <summary>"a1" style: files a–g from the left, ranks 1–9 from Red's end.</summary>
    public static string Name(int cell) => $"{(char)('a' + JgRules.Col(cell))}{JgRules.Rows - JgRules.Row(cell)}";

    public static int Parse(string name) => JgRules.CellAt(JgRules.Rows - (name[1] - '0'), name[0] - 'a');

    /// <summary>The moves as text for the archive: "a1-a2" moved, "a1xa2" took.</summary>
    public string MovesText() => string.Join(' ', _history);
}
