using System.Collections.Concurrent;

namespace GameWeb.Games.Xiangqi.Puzzles;

/// <summary>
/// Composes checkmate puzzles: sets up random positions, keeps those the solver proves to have exactly one
/// solution, and changes them a little at a time to find longer ones. Runs on the developer's PC
/// (see <see cref="XqPuzzleCommand"/>), never on the site.
/// </summary>
public static class XqPuzzleMaker
{
    public sealed record Candidate(string Fen, int Moves, IReadOnlyList<XqMove> Line, int Score, string Material);

    const int MaxMoves = 5;
    static readonly int[] AdvisorRed = [Sq.At(0, 3), Sq.At(0, 5), Sq.At(1, 4), Sq.At(2, 3), Sq.At(2, 5)];
    static readonly int[] ElephantRed = [Sq.At(0, 2), Sq.At(0, 6), Sq.At(2, 0), Sq.At(2, 4), Sq.At(2, 8), Sq.At(4, 2), Sq.At(4, 6)];
    static readonly int[] Attackers = [Pieces.Chariot, Pieces.Horse, Pieces.Cannon, Pieces.Soldier];

    public static List<Candidate> Compose(TimeSpan time, int threads, int seed)
    {
        var found = new ConcurrentDictionary<string, Candidate>();
        var until = DateTime.UtcNow + time;
        Parallel.For(0, threads, new ParallelOptions { MaxDegreeOfParallelism = threads }, t =>
        {
            var rng = new Random(seed + t);
            while (DateTime.UtcNow < until)
            {
                int[] board = RandomBoard(rng);
                int best = Distance(board);
                if (best == 0) continue;
                // Climb: change one piece at a time, keeping changes that don't make the checkmate shorter.
                for (int step = 0, stuck = 0; step < 400 && stuck < 120 && DateTime.UtcNow < until; step++)
                {
                    if (best >= 1 && Judge(board, best) is { } c) found.TryAdd(Key(c.Fen), c);
                    var next = Mutate(board, rng);
                    int distance = Distance(next);
                    if (distance < best || distance == 0) { stuck++; continue; }
                    stuck = distance > best ? 0 : stuck + 1;
                    (board, best) = (next, distance);
                }
            }
        });
        return [.. found.Values];
    }

    /// <summary>The same position mirrored left to right counts as the same puzzle.</summary>
    static string Key(string fen)
    {
        var rows = fen.Split(' ')[0];
        var mirrored = string.Join('/', rows.Split('/').Select(r => new string(r.Reverse().ToArray())));
        return string.CompareOrdinal(rows, mirrored) < 0 ? rows : mirrored;
    }

    static XqPosition? ToPosition(int[] board)
    {
        var pos = XqPosition.FromBoard(board, XqSide.Red);
        return pos.InCheck(XqSide.Black) || pos.InCheck(XqSide.Red) ? null : pos;
    }

    static int Distance(int[] board) => ToPosition(board) is { } pos ? new XqMateSolver().Distance(pos, MaxMoves) : 0;

    static int[] RandomBoard(Random rng)
    {
        var board = new int[90];
        board[Sq.At(7 + (rng.Next(4) == 0 ? rng.Next(3) : 2 - rng.Next(2)), 3 + rng.Next(3))] = -Pieces.General;
        board[Sq.At(rng.Next(3) == 0 ? 1 : 0, 3 + rng.Next(3))] = Pieces.General;
        for (int i = 2 + rng.Next(3); i > 0; i--) Place(board, Attackers[rng.Next(4)], rng);
        for (int i = rng.Next(4); i > 0; i--) Place(board, -Attackers[rng.Next(4)], rng);
        for (int i = rng.Next(3); i > 0; i--) Place(board, -Pieces.Advisor, rng);
        for (int i = rng.Next(3); i > 0; i--) Place(board, -Pieces.Elephant, rng);
        if (rng.Next(3) == 0) Place(board, Pieces.Advisor, rng);
        if (rng.Next(3) == 0) Place(board, Pieces.Elephant, rng);
        return board;
    }

    static readonly int[] MaxOf = [0, 1, 2, 2, 2, 2, 2, 3];

    static void Place(int[] board, int piece, Random rng)
    {
        if (board.Count(p => p == piece) >= MaxOf[Pieces.Type(piece)]) return;
        for (int tries = 0; tries < 20; tries++)
        {
            int sq = RandomSquare(piece, rng);
            if (board[sq] != 0) continue;
            board[sq] = piece;
            return;
        }
    }

    static int RandomSquare(int piece, Random rng)
    {
        // Worked out for Red, then turned round for Black.
        int type = Pieces.Type(piece);
        int sq = type switch
        {
            Pieces.General => Sq.At(rng.Next(3), 3 + rng.Next(3)),
            Pieces.Advisor => AdvisorRed[rng.Next(AdvisorRed.Length)],
            Pieces.Elephant => ElephantRed[rng.Next(ElephantRed.Length)],
            // Across the river, except on the last rank, where a soldier is nearly useless.
            Pieces.Soldier => Sq.At(5 + rng.Next(4), rng.Next(9)),
            _ => Sq.At(rng.Next(4) == 0 ? rng.Next(10) : 4 + rng.Next(6), rng.Next(9)),
        };
        return piece > 0 ? sq : 89 - sq;
    }

    static int[] Mutate(int[] board, Random rng)
    {
        var next = (int[])board.Clone();
        var squares = Enumerable.Range(0, 90).Where(s => next[s] != 0).ToList();
        int from = squares[rng.Next(squares.Count)], piece = next[from];
        bool general = Pieces.Type(piece) == Pieces.General;
        switch (rng.Next(5))
        {
            case 0 when squares.Count < 14:
                int side = rng.Next(3) == 0 ? 1 : -1;
                Place(next, side * (rng.Next(3) == 0 ? 2 + rng.Next(2) : Attackers[rng.Next(4)]), rng);
                break;
            case 1 when !general && squares.Count > 5:
                next[from] = 0;
                break;
            default:
                int to = RandomSquare(piece, rng);
                if (next[to] == 0) (next[from], next[to]) = (0, piece);
                break;
        }
        return next;
    }

    /// <summary>A position worth showing: one solution, no idle red attackers, no spare black pieces. Otherwise null.</summary>
    static Candidate? Judge(int[] board, int moves)
    {
        var solver = new XqMateSolver();
        var pos = ToPosition(board)!;
        if (solver.UniqueLine(pos, moves) is null) return null;

        // Take away every piece that makes no difference, black ones first, then red defenders.
        board = (int[])board.Clone();
        bool danger = InDanger(pos);
        foreach (int sq in Enumerable.Range(0, 90).Where(s => board[s] != 0 && Pieces.Type(board[s]) != Pieces.General).OrderBy(s => board[s]))
        {
            int piece = board[sq];
            board[sq] = 0;
            bool same = ToPosition(board) is { } without
                && new XqMateSolver().UniqueLine(without, moves) is not null
                && (!danger || InDanger(without));
            // An attacker that isn't needed would give the puzzle away or mislead for no reason.
            if (!same) board[sq] = piece;
        }
        pos = ToPosition(board)!;
        solver = new XqMateSolver();
        var line = solver.UniqueLine(pos, moves);
        if (line is null) return null;
        int red = board.Count(p => p is Pieces.Chariot or Pieces.Horse or Pieces.Cannon or Pieces.Soldier);
        if (red < 2 || board.Count(p => p < 0) < 2) return null;

        // Play it through for what makes it interesting.
        int score = danger ? 3 : 0;
        var walk = pos.Clone();
        var movers = new HashSet<int>();
        int givenUp = 0, firstCapture = walk[line[0].To];
        for (int i = 0; i < line.Count; i++)
        {
            if (i % 2 == 0) movers.Add(walk[line[i].From]);
            else if (Pieces.Type(walk[line[i].To]) is Pieces.Chariot) givenUp += 2;
            else if (Pieces.Type(walk[line[i].To]) is Pieces.Horse or Pieces.Cannon or Pieces.Soldier) givenUp++;
            walk.Make(line[i]);
        }
        // Simply taking a strong piece with check is too obvious a start.
        if (moves > 1 && Pieces.Type(firstCapture) is Pieces.Chariot or Pieces.Horse or Pieces.Cannon) return null;
        score += givenUp * 2 + movers.Count * 2 + (solver.WinningMoves(pos, moves + 1).Count == 1 ? 2 : 0);
        if (moves == 1 && solver.WinningMoves(pos, 1).Count > 1) return null;
        string material = string.Concat(board.Where(p => p is >= Pieces.Horse).OrderDescending().Select(Pieces.FenChar));
        return new Candidate(pos.ToFen(), moves, line, score, material);
    }

    /// <summary>Red can't take its time: Black would checkmate first.</summary>
    static bool InDanger(XqPosition pos) => new XqMateSolver().Mates(pos.WithSideToMove(XqSide.Black), 2);

    /// <summary>The best of each length, without too many using the same red pieces or starting with the same move.</summary>
    public static List<Candidate> Select(IEnumerable<Candidate> all, int moves, int count)
    {
        var ranked = all.Where(c => c.Moves == moves).OrderByDescending(c => c.Score).ThenBy(c => c.Fen, StringComparer.Ordinal).ToList();
        var chosen = new List<Candidate>();
        for (int limit = 4; chosen.Count < count && limit <= 64; limit *= 2)
        {
            chosen.Clear();
            var materials = new Dictionary<string, int>();
            foreach (var c in ranked)
            {
                if (chosen.Count == count) break;
                if (materials.GetValueOrDefault(c.Material) >= limit) continue;
                // Near-copies differ by a piece or two: skip those.
                if (chosen.Any(o => Difference(o.Fen, c.Fen) <= 4)) continue;
                materials[c.Material] = materials.GetValueOrDefault(c.Material) + 1;
                chosen.Add(c);
            }
        }
        return chosen;
    }

    static int Difference(string a, string b)
    {
        int[] x = XqPosition.FromFen(a).BoardCopy(), y = XqPosition.FromFen(b).BoardCopy();
        int same = 0, mirrored = 0;
        for (int sq = 0; sq < 90; sq++)
        {
            if (x[sq] != y[sq]) same++;
            if (x[sq] != y[Sq.At(Sq.Rank(sq), 8 - Sq.File(sq))]) mirrored++;
        }
        return Math.Min(same, mirrored);
    }
}
