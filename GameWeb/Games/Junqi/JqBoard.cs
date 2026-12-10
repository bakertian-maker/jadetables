namespace GameWeb.Games.Junqi;

/// <summary>Piece types, weakest to strongest for the ranked ones (Engineer 1 … Marshal 9).</summary>
public enum JqType : byte { Flag, Mine, Bomb, Engineer, Platoon, Company, Battalion, Regiment, Brigade, Division, Corps, Marshal }

/// <summary>Red sits at the bottom (rows 6–11) and moves first; Blue sits at the top (rows 0–5).</summary>
public enum JqSide : byte { Red, Blue }

/// <summary>
/// The two-player Junqi (军棋) board: 5 columns by 12 rows, a cell is row * 5 + column (0..59).
/// Each half has 25 posts, 5 camps (行营) where a piece cannot be attacked, and 2 headquarters (大本营)
/// a piece never leaves. Roads join neighbouring posts (and camps diagonally); railways (铁路) let a
/// piece travel any distance in a straight line, and an engineer round corners too. The halves meet
/// only in columns 0, 2 and 4; columns 1 and 3 are blocked by the mountains (山界).
/// </summary>
public static class JqBoard
{
    public const int Cols = 5, Rows = 12, Cells = 60;

    public static int Cell(int row, int col) => row * Cols + col;
    public static int Row(int cell) => cell / Cols;
    public static int Col(int cell) => cell % Cols;

    public static readonly JqType[] Types = Enum.GetValues<JqType>();

    /// <summary>How many of each piece a side starts with (25 in all).</summary>
    public static int StartCount(JqType t) => t switch
    {
        JqType.Marshal or JqType.Corps or JqType.Flag => 1,
        JqType.Division or JqType.Brigade or JqType.Regiment or JqType.Battalion or JqType.Bomb => 2,
        _ => 3,   // Company, Platoon, Engineer, Mine
    };

    /// <summary>Combat rank: Engineer 1 … Marshal 9; 0 for the flag, mines and bombs.</summary>
    public static int Rank(JqType t) => t >= JqType.Engineer ? (int)t - (int)JqType.Engineer + 1 : 0;

    public static bool CanMove(JqType t) => t is not (JqType.Flag or JqType.Mine);

    static readonly HashSet<int> CampSet = [Cell(2, 1), Cell(2, 3), Cell(3, 2), Cell(4, 1), Cell(4, 3), Cell(7, 1), Cell(7, 3), Cell(8, 2), Cell(9, 1), Cell(9, 3)];
    static readonly HashSet<int> HqSet = [Cell(0, 1), Cell(0, 3), Cell(11, 1), Cell(11, 3)];

    public static bool IsCamp(int cell) => CampSet.Contains(cell);
    public static bool IsHq(int cell) => HqSet.Contains(cell);

    public static JqSide HalfOf(int cell) => Row(cell) >= 6 ? JqSide.Red : JqSide.Blue;

    /// <summary>Rows counted from a side's own back row: 0 = back row (with the headquarters), 5 = front row.</summary>
    public static int RowFromBack(JqSide side, int cell) => side == JqSide.Red ? 11 - Row(cell) : Row(cell);

    /// <summary>The 25 posts where a side sets up, in a fixed order (front row first, left to right).</summary>
    public static IReadOnlyList<int> SetupCells(JqSide side) => side == JqSide.Red ? RedSetup : BlueSetup;

    static readonly int[] RedSetup = Enumerable.Range(30, 30).Where(c => !IsCamp(c)).ToArray();
    static readonly int[] BlueSetup = Enumerable.Range(0, 30).Reverse().Where(c => !IsCamp(c)).ToArray();

    /// <summary>Where a piece may start: the flag in a headquarters, mines in the back two rows, bombs off the front row.</summary>
    public static bool CanStartAt(JqType t, JqSide side, int cell) => t switch
    {
        JqType.Flag => IsHq(cell),
        JqType.Mine => RowFromBack(side, cell) <= 1,
        JqType.Bomb => RowFromBack(side, cell) != 5,
        _ => true,
    };

    static readonly List<int>[] RoadNeighbours = BuildRoads();
    static readonly List<int>[] RailNeighbours = BuildRails();

    public static IReadOnlyList<int> Roads(int cell) => RoadNeighbours[cell];
    public static IReadOnlyList<int> Rails(int cell) => RailNeighbours[cell];
    public static bool IsRail(int cell) => RailNeighbours[cell].Count > 0;

    static List<int>[] BuildRoads()
    {
        var n = Enumerable.Range(0, Cells).Select(_ => new List<int>()).ToArray();
        void Link(int a, int b) { if (!n[a].Contains(b)) { n[a].Add(b); n[b].Add(a); } }
        for (int r = 0; r < Rows; r++)
            for (int c = 0; c < Cols; c++)
            {
                if (c + 1 < Cols) Link(Cell(r, c), Cell(r, c + 1));
                if (r + 1 < Rows && (r != 5 || c % 2 == 0)) Link(Cell(r, c), Cell(r + 1, c));
            }
        foreach (var camp in CampSet)
        {
            int r = Row(camp), c = Col(camp);
            foreach (var (dr, dc) in new[] { (-1, -1), (-1, 1), (1, -1), (1, 1) })
                Link(camp, Cell(r + dr, c + dc));
        }
        return n;
    }

    static List<int>[] BuildRails()
    {
        var n = Enumerable.Range(0, Cells).Select(_ => new List<int>()).ToArray();
        void Link(int a, int b) { n[a].Add(b); n[b].Add(a); }
        foreach (var r in new[] { 1, 5, 6, 10 })
            for (int c = 0; c < Cols - 1; c++) Link(Cell(r, c), Cell(r, c + 1));
        foreach (var c in new[] { 0, 4 })
            for (int r = 1; r < 10; r++) Link(Cell(r, c), Cell(r + 1, c));
        Link(Cell(5, 2), Cell(6, 2));
        return n;
    }

    /// <summary>All road and railway links (each once), for drawing the board.</summary>
    public static IEnumerable<(int A, int B, bool Rail)> Links()
    {
        for (int a = 0; a < Cells; a++)
        {
            foreach (var b in RailNeighbours[a]) if (a < b) yield return (a, b, true);
            foreach (var b in RoadNeighbours[a]) if (a < b && !RailNeighbours[a].Contains(b)) yield return (a, b, false);
        }
    }

    public static JqSide Other(JqSide s) => s == JqSide.Red ? JqSide.Blue : JqSide.Red;
}
