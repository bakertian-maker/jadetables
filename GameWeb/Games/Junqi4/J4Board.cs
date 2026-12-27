using GameWeb.Games.Junqi;

namespace GameWeb.Games.Junqi4;

/// <summary>
/// The four-player Junqi (四国军棋) board: a cross on a 17 × 17 grid (cell = row * 17 + col). Each
/// player's arm is the same 5 × 6 area as half of the two-player board, with its camps and two
/// headquarters, facing a centre of nine railway stations (rows and columns 6, 8 and 10). Railways:
/// each arm's back railway row; long straight lines down columns 6, 8, 10 and across rows 6, 8, 10
/// through the centre; and a ring made of the four front rows joined by curves at the corners.
/// Seats: 0 South, 1 East, 2 North, 3 West, playing in that order; partners sit opposite (0 + 2, 1 + 3).
/// </summary>
public static class J4Board
{
    public const int N = 17, Cells = N * N, Seats = 4;

    public static int Cell(int row, int col) => row * N + col;
    public static int Row(int cell) => cell / N;
    public static int Col(int cell) => cell % N;
    public static int TeamOf(int seat) => seat % 2;
    public static int PartnerOf(int seat) => (seat + 2) % 4;
    public static bool AreEnemies(int a, int b) => TeamOf(a) != TeamOf(b);

    /// <summary>A post in a seat's arm, by local row (0 back … 5 front) and column (0 … 4).</summary>
    public static int ArmCell(int seat, int lr, int lc) => seat switch
    {
        0 => Cell(16 - lr, 6 + lc),
        1 => Cell(10 - lc, 16 - lr),
        2 => Cell(lr, 10 - lc),
        _ => Cell(6 + lc, lr),
    };

    static readonly bool[] Post = new bool[Cells];
    static readonly int[] Arm = Enumerable.Repeat(-1, Cells).ToArray();
    static readonly int[] LocalRow = Enumerable.Repeat(-1, Cells).ToArray();
    static readonly int[] LocalCol = Enumerable.Repeat(-1, Cells).ToArray();
    static readonly bool[] Camp = new bool[Cells];
    static readonly bool[] Hq = new bool[Cells];
    public static readonly IReadOnlyList<int> CenterStations;
    public static readonly IReadOnlyList<int> AllPosts;

    static readonly List<int>[] RoadAdj;
    static readonly List<int>[] RailAdj;
    /// <summary>Railway lines in order; Cyclic marks the ring.</summary>
    public static readonly IReadOnlyList<(int[] Cells, bool Cyclic)> Lines;
    static readonly List<(int Line, int Pos)>[] OnLines;

    static J4Board()
    {
        for (int s = 0; s < Seats; s++)
            for (int lr = 0; lr < 6; lr++)
                for (int lc = 0; lc < 5; lc++)
                {
                    int c = ArmCell(s, lr, lc);
                    Post[c] = true; Arm[c] = s; LocalRow[c] = lr; LocalCol[c] = lc;
                    if ((lr, lc) is (2, 1) or (2, 3) or (3, 2) or (4, 1) or (4, 3)) Camp[c] = true;
                    if ((lr, lc) is (0, 1) or (0, 3)) Hq[c] = true;
                }
        var centre = new List<int>();
        foreach (var r in new[] { 6, 8, 10 })
            foreach (var c in new[] { 6, 8, 10 }) { centre.Add(Cell(r, c)); Post[Cell(r, c)] = true; }
        CenterStations = centre;
        AllPosts = Enumerable.Range(0, Cells).Where(c => Post[c]).ToList();

        var lines = new List<(int[], bool)>();
        int[] Col(int col, IEnumerable<int> rows) => rows.Select(r => Cell(r, col)).ToArray();
        int[] Row(int row, IEnumerable<int> cols) => cols.Select(c => Cell(row, c)).ToArray();
        int[] longRun = [1, 2, 3, 4, 5, 6, 8, 10, 11, 12, 13, 14, 15];
        int[] shortRun = [5, 6, 8, 10, 11];
        lines.Add((Col(6, longRun), false));
        lines.Add((Col(10, longRun), false));
        lines.Add((Col(8, shortRun), false));
        lines.Add((Row(6, longRun), false));
        lines.Add((Row(10, longRun), false));
        lines.Add((Row(8, shortRun), false));
        for (int s = 0; s < Seats; s++) lines.Add((Enumerable.Range(0, 5).Select(lc => ArmCell(s, 1, lc)).ToArray(), false));
        var ring = new List<int>();
        for (int s = 0; s < Seats; s++) ring.AddRange(Enumerable.Range(0, 5).Select(lc => ArmCell(s, 5, lc)));
        lines.Add((ring.ToArray(), true));
        Lines = lines;

        RoadAdj = Enumerable.Range(0, Cells).Select(_ => new List<int>()).ToArray();
        RailAdj = Enumerable.Range(0, Cells).Select(_ => new List<int>()).ToArray();
        OnLines = Enumerable.Range(0, Cells).Select(_ => new List<(int, int)>()).ToArray();
        void Link(List<int>[] adj, int a, int b) { if (!adj[a].Contains(b)) { adj[a].Add(b); adj[b].Add(a); } }
        for (int li = 0; li < lines.Count; li++)
        {
            var (cells, cyclic) = lines[li];
            for (int i = 0; i < cells.Length; i++)
            {
                OnLines[cells[i]].Add((li, i));
                if (i + 1 < cells.Length) Link(RailAdj, cells[i], cells[i + 1]);
            }
            if (cyclic) Link(RailAdj, cells[^1], cells[0]);
        }
        for (int s = 0; s < Seats; s++)
            for (int lr = 0; lr < 6; lr++)
                for (int lc = 0; lc < 5; lc++)
                {
                    int c = ArmCell(s, lr, lc);
                    if (lr + 1 < 6) Link(RoadAdj, c, ArmCell(s, lr + 1, lc));
                    if (lc + 1 < 5) Link(RoadAdj, c, ArmCell(s, lr, lc + 1));
                    if (Camp[c])
                        foreach (var (dr, dc) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) })
                            Link(RoadAdj, c, ArmCell(s, lr + dr, lc + dc));
                }
        for (int c = 0; c < Cells; c++)
            foreach (var n in RailAdj[c]) Link(RoadAdj, c, n);
    }

    public static bool IsPost(int cell) => cell is >= 0 and < Cells && Post[cell];
    public static bool IsCamp(int cell) => Camp[cell];
    public static bool IsHq(int cell) => Hq[cell];
    public static bool IsRail(int cell) => RailAdj[cell].Count > 0;
    /// <summary>The seat whose arm holds this post, or −1 in the centre.</summary>
    public static int ArmOf(int cell) => Arm[cell];
    /// <summary>Rows from the arm's back (0, with the headquarters) to its front (5).</summary>
    public static int RowFromBack(int cell) => LocalRow[cell];
    public static IReadOnlyList<int> Roads(int cell) => RoadAdj[cell];
    public static IReadOnlyList<int> Rails(int cell) => RailAdj[cell];
    public static IReadOnlyList<(int Line, int Pos)> LinesThrough(int cell) => OnLines[cell];

    /// <summary>The 25 posts where a seat sets up (front row first), the same order as the two-player game's.</summary>
    public static IReadOnlyList<int> SetupCells(int seat)
    {
        var list = new List<int>();
        for (int lr = 5; lr >= 0; lr--)
            for (int lc = 0; lc < 5; lc++)
            {
                int c = ArmCell(seat, lr, lc);
                if (!Camp[c]) list.Add(c);
            }
        return list;
    }

    /// <summary>Where a piece may start: the flag in a headquarters, mines in the back two rows, bombs off the front row.</summary>
    public static bool CanStartAt(JqType t, int cell) => t switch
    {
        JqType.Flag => IsHq(cell),
        JqType.Mine => RowFromBack(cell) <= 1,
        JqType.Bomb => RowFromBack(cell) != 5,
        _ => true,
    };

    /// <summary>All road and railway links (each once), for drawing; curves are the ring's corner links.</summary>
    public static IEnumerable<(int A, int B, bool Rail)> Links()
    {
        for (int a = 0; a < Cells; a++)
        {
            foreach (var b in RailAdj[a]) if (a < b) yield return (a, b, true);
            foreach (var b in RoadAdj[a]) if (a < b && !RailAdj[a].Contains(b)) yield return (a, b, false);
        }
    }

    /// <summary>Road distance between posts, ignoring pieces (for the computer's sense of direction).</summary>
    public static int[] DistancesFrom(IEnumerable<int> sources)
    {
        var dist = Enumerable.Repeat(int.MaxValue, Cells).ToArray();
        var q = new Queue<int>();
        foreach (var s in sources) { dist[s] = 0; q.Enqueue(s); }
        while (q.Count > 0)
        {
            int c = q.Dequeue();
            foreach (var n in RoadAdj[c])
                if (dist[n] == int.MaxValue) { dist[n] = dist[c] + 1; q.Enqueue(n); }
        }
        return dist;
    }
}
