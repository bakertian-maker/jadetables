namespace GameWeb.Games.Gomoku;

public enum GmSide { Black, White }

public enum GmEnd { None, Five, Resigned, BoardFull }

/// <summary>
/// One game of Gomoku (五子棋), freestyle rules: on a 15×15 board, Black then White place one stone
/// at a time on the empty points, and the first to make five or more in a row (across, down or
/// diagonally) wins. A full board with no five is a draw. No timers or I/O: the room drives it.
/// </summary>
public sealed class GmGame
{
    public const int Size = 15;
    public const int Cells = Size * Size;
    public const int Center = Size / 2 * Size + Size / 2;

    /// <summary>0 empty, 1 Black, 2 White.</summary>
    readonly byte[] _board = new byte[Cells];
    readonly List<int> _history = [];

    public GmSide ToMove { get; private set; } = GmSide.Black;
    public GmSide? Winner { get; private set; }
    public GmEnd End { get; private set; }
    public bool IsOver => End != GmEnd.None;
    /// <summary>The five (or more) that won, in order along the line.</summary>
    public IReadOnlyList<int> WinningLine { get; private set; } = [];
    public IReadOnlyList<int> History => _history;
    public int? LastMove => _history.Count > 0 ? _history[^1] : null;
    /// <summary>Changes on every move (used for timers and hints).</summary>
    public int Version { get; private set; }

    public static int Row(int cell) => cell / Size;
    public static int Col(int cell) => cell % Size;
    public static int CellAt(int row, int col) => row * Size + col;
    public static bool OnBoard(int row, int col) => row is >= 0 and < Size && col is >= 0 and < Size;
    public static byte StoneOf(GmSide side) => side == GmSide.Black ? (byte)1 : (byte)2;
    public static GmSide Other(GmSide side) => side == GmSide.Black ? GmSide.White : GmSide.Black;

    /// <summary>What stands on a point: 0 empty, 1 Black, 2 White.</summary>
    public byte At(int cell) => _board[cell];
    public ReadOnlySpan<byte> Board => _board;

    /// <summary>"H8" style: columns A–O from the left, rows 1–15 from the bottom.</summary>
    public static string Name(int cell) => $"{(char)('A' + Col(cell))}{Size - Row(cell)}";

    public bool Place(GmSide side, int cell)
    {
        if (IsOver || side != ToMove || cell is < 0 or >= Cells || _board[cell] != 0) return false;
        _board[cell] = StoneOf(side);
        _history.Add(cell);
        Version++;
        if (FiveThrough(cell) is { } line)
        {
            WinningLine = line;
            Winner = side;
            End = GmEnd.Five;
        }
        else if (_history.Count == Cells)
        {
            End = GmEnd.BoardFull;
        }
        else ToMove = Other(side);
        return true;
    }

    public bool Resign(GmSide side)
    {
        if (IsOver) return false;
        Winner = Other(side);
        End = GmEnd.Resigned;
        Version++;
        return true;
    }

    static readonly (int Dr, int Dc)[] Directions = [(0, 1), (1, 0), (1, 1), (1, -1)];

    /// <summary>The run of five or more through this stone, if there is one.</summary>
    List<int>? FiveThrough(int cell)
    {
        byte stone = _board[cell];
        int r = Row(cell), c = Col(cell);
        foreach (var (dr, dc) in Directions)
        {
            var line = new List<int> { cell };
            for (int k = 1; OnBoard(r - dr * k, c - dc * k) && _board[CellAt(r - dr * k, c - dc * k)] == stone; k++)
                line.Insert(0, CellAt(r - dr * k, c - dc * k));
            for (int k = 1; OnBoard(r + dr * k, c + dc * k) && _board[CellAt(r + dr * k, c + dc * k)] == stone; k++)
                line.Add(CellAt(r + dr * k, c + dc * k));
            if (line.Count >= 5) return line;
        }
        return null;
    }

    /// <summary>The moves as text for the archive: "H8 I9 …".</summary>
    public string MovesText() => string.Join(' ', _history.Select(Name));

    /// <summary>Test hook: plays these points in turn (Black first), e.g. "H8 H9 I8".</summary>
    internal void PlayForTest(string moves)
    {
        foreach (var m in moves.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            if (!Place(ToMove, Parse(m))) throw new InvalidOperationException($"illegal {m}");
    }

    /// <summary>"H8" to a cell number.</summary>
    public static int Parse(string name) => CellAt(Size - int.Parse(name[1..]), char.ToUpperInvariant(name[0]) - 'A');
}
