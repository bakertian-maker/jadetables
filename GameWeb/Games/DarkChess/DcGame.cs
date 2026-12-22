using GameWeb.Games.Xiangqi;

namespace GameWeb.Games.DarkChess;

public enum DcEnd { None, AllCaptured, NoMoves, Resigned, Repetition, NoProgress }

/// <summary>Turning a piece over (<see cref="From"/> == <see cref="To"/>), or moving / capturing with one.</summary>
public readonly record struct DcMove(int From, int To)
{
    public bool IsFlip => From == To;
    public static DcMove Flip(int cell) => new(cell, cell);
}

/// <summary>
/// The movement and capture rules, on a board both players can see: 0 empty, <see cref="Hidden"/> a
/// face-down piece, otherwise a Xiangqi piece (positive Red, negative Black).
/// </summary>
public static class DcRules
{
    public const int Rows = 4, Cols = 8, Cells = Rows * Cols;
    /// <summary>A face-down piece on a visible board.</summary>
    public const sbyte Hidden = 100;

    public static int Row(int cell) => cell / Cols;
    public static int Col(int cell) => cell % Cols;
    public static int CellAt(int row, int col) => row * Cols + col;
    static readonly (int Dr, int Dc)[] Directions = [(-1, 0), (1, 0), (0, -1), (0, 1)];

    /// <summary>For each cell and direction, the cells in that direction, nearest first.</summary>
    public static readonly int[][][] Rays = BuildRays();

    static int[][][] BuildRays() => Enumerable.Range(0, Cells).Select(cell => Directions.Select(d =>
    {
        var ray = new List<int>();
        for (int r = Row(cell) + d.Dr, c = Col(cell) + d.Dc; r is >= 0 and < Rows && c is >= 0 and < Cols; r += d.Dr, c += d.Dc)
            ray.Add(CellAt(r, c));
        return ray.ToArray();
    }).ToArray()).ToArray();

    /// <summary>How many of each type a side starts with, by <see cref="Pieces"/> type.</summary>
    public static readonly int[] StartCount = [0, 1, 2, 2, 2, 2, 2, 5];

    /// <summary>General 7, Advisor 6, Elephant 5, Chariot 4, Horse 3, Cannon 2, Soldier 1.</summary>
    static readonly int[] Rank = [0, 7, 6, 5, 3, 4, 2, 1];

    /// <summary>
    /// Can a piece of this type take that one from the next square? Equal or lower rank, except that a
    /// soldier takes a general and a general can't take a soldier. Cannons never take this way: they jump.
    /// </summary>
    public static bool TakesAdjacent(int attacker, int defender) => attacker switch
    {
        Pieces.Cannon => false,
        Pieces.General => defender != Pieces.Soldier,
        Pieces.Soldier => defender is Pieces.Soldier or Pieces.General,
        _ => Rank[attacker] >= Rank[defender],
    };

    public static bool SameSide(int a, int b) => a > 0 == b > 0;

    /// <summary>More than any side can ever have at once (16 pieces, 4 directions, plus cannon jumps).</summary>
    public const int MaxMoves = 80;

    /// <summary>Writes the moves and captures of the piece on <paramref name="from"/> (not flips); returns the new count.</summary>
    static int AddMoves(ReadOnlySpan<sbyte> board, int from, Span<DcMove> moves, int n, bool capturesOnly)
    {
        int piece = board[from];
        int type = Pieces.Type(piece);
        foreach (var ray in Rays[from])
        {
            if (ray.Length == 0) continue;
            int next = board[ray[0]];
            if (next == 0)
            {
                if (!capturesOnly) moves[n++] = new(from, ray[0]);
            }
            else if (next != Hidden && !SameSide(piece, next) && TakesAdjacent(type, Pieces.Type(next)))
                moves[n++] = new(from, ray[0]);

            if (type != Pieces.Cannon) continue;
            // A cannon jumps exactly one piece (either side's, or face down) and takes the next one it meets.
            int seen = 0;
            foreach (var cell in ray)
            {
                int p = board[cell];
                if (p == 0) continue;
                if (++seen < 2) continue;
                if (p != Hidden && !SameSide(piece, p)) moves[n++] = new(from, cell);
                break;
            }
        }
        return n;
    }

    /// <summary>
    /// The moves and captures of one side (<paramref name="sign"/>: 1 Red, -1 Black), without flips.
    /// Returns how many were written to <paramref name="moves"/>.
    /// </summary>
    public static int SideMoves(ReadOnlySpan<sbyte> board, int sign, Span<DcMove> moves, bool capturesOnly = false)
    {
        int n = 0;
        for (int cell = 0; cell < Cells; cell++)
            if (board[cell] != 0 && board[cell] != Hidden && board[cell] > 0 == sign > 0) n = AddMoves(board, cell, moves, n, capturesOnly);
        return n;
    }

    public static List<DcMove> SideMoves(ReadOnlySpan<sbyte> board, int sign)
    {
        Span<DcMove> buffer = stackalloc DcMove[MaxMoves];
        return [.. buffer[..SideMoves(board, sign, buffer)]];
    }
}

/// <summary>
/// One game of Chinese Dark Chess (暗棋), Taiwanese rules: the 32 Xiangqi pieces lie face down on a 4×8
/// board. On each turn a player turns a piece over, or moves one of their own face-up pieces one step,
/// or captures. The colour of the first piece turned over is the first player's colour. A side with no
/// pieces left, or no move to make, loses. No timers or I/O: the room drives it.
/// </summary>
public sealed class DcGame
{
    /// <summary>Half-moves without a capture or a piece turned over before the game is drawn.</summary>
    public const int NoProgressLimit = 50;

    readonly sbyte[] _pieces = new sbyte[DcRules.Cells];
    readonly bool[] _faceDown = new bool[DcRules.Cells];
    readonly List<string> _history = [];
    readonly List<int> _captured = [];
    readonly Dictionary<string, int> _positions = [];

    public DcGame(Random rng) : this(Shuffled(rng)) { }

    internal DcGame(IReadOnlyList<int> pieces, bool faceDown = true)
    {
        for (int i = 0; i < DcRules.Cells; i++)
        {
            _pieces[i] = (sbyte)pieces[i];
            _faceDown[i] = faceDown && pieces[i] != 0;
        }
        Deal = string.Concat(_pieces.Select(p => p == 0 ? '.' : Pieces.FenChar(p)));
    }

    static int[] Shuffled(Random rng)
    {
        var all = new[] { 1, -1 }.SelectMany(sign => Enumerable.Range(1, 7)
            .SelectMany(t => Enumerable.Repeat(sign * t, DcRules.StartCount[t]))).ToArray();
        rng.Shuffle(all);
        return all;
    }

    /// <summary>The whole starting layout, one letter per square. Secret until the game is over.</summary>
    public string Deal { get; }
    /// <summary>Whose turn: 0 the player who went first, 1 the other.</summary>
    public int ToMove { get; private set; }
    /// <summary>The first player's colour, known once the first piece is turned over.</summary>
    public XqSide? FirstColour { get; private set; }
    /// <summary>The winning player (0 or 1), or null.</summary>
    public int? Winner { get; private set; }
    public DcEnd End { get; private set; }
    public bool IsOver => End != DcEnd.None;
    public DcMove? LastMove { get; private set; }
    /// <summary>Taken pieces, in order.</summary>
    public IReadOnlyList<int> Captured => _captured;
    public int MoveCount => _history.Count;
    public int SinceProgress { get; private set; }
    /// <summary>Changes on every move (used for timers and hints).</summary>
    public int Version { get; private set; }

    /// <summary>A player's colour. Before the first piece is turned over nobody has one.</summary>
    public XqSide? ColourOf(int player) => FirstColour is not XqSide first ? null : player == 0 ? first : Pieces.Other(first);

    /// <summary>What a player can see on a square: 0 empty, <see cref="DcRules.Hidden"/> face down, or the piece.</summary>
    public sbyte At(int cell) => _faceDown[cell] ? DcRules.Hidden : _pieces[cell];

    public sbyte[] VisibleBoard()
    {
        var b = new sbyte[DcRules.Cells];
        for (int i = 0; i < b.Length; i++) b[i] = At(i);
        return b;
    }

    public int FaceDownCount => _faceDown.Count(d => d);

    /// <summary>Everything the player to move may do.</summary>
    public List<DcMove> LegalMoves()
    {
        if (IsOver) return [];
        var moves = ColourOf(ToMove) is XqSide colour ? DcRules.SideMoves(VisibleBoard(), colour == XqSide.Red ? 1 : -1) : [];
        for (int i = 0; i < DcRules.Cells; i++)
            if (_faceDown[i]) moves.Add(DcMove.Flip(i));
        return moves;
    }

    public bool Play(int player, DcMove move)
    {
        if (IsOver || player != ToMove || !LegalMoves().Contains(move)) return false;
        bool progress = true;
        if (move.IsFlip)
        {
            _faceDown[move.From] = false;
            FirstColour ??= Pieces.SideOf(_pieces[move.From]);
            _history.Add(Name(move.From));
        }
        else
        {
            int taken = _pieces[move.To];
            progress = taken != 0;
            if (progress) _captured.Add(taken);
            _pieces[move.To] = _pieces[move.From];
            _pieces[move.From] = 0;
            _history.Add($"{Name(move.From)}{(progress ? 'x' : '-')}{Name(move.To)}");
        }
        LastMove = move;
        Version++;
        SinceProgress = progress ? 0 : SinceProgress + 1;
        if (progress) _positions.Clear();   // earlier positions can't come back
        ToMove = 1 - ToMove;
        CheckEnd();
        return true;
    }

    void CheckEnd()
    {
        int colour = ColourOf(ToMove) == XqSide.Red ? 1 : -1;
        if (!_pieces.Any(p => p != 0 && p > 0 == colour > 0)) Finish(1 - ToMove, DcEnd.AllCaptured);
        else if (LegalMoves().Count == 0) Finish(1 - ToMove, DcEnd.NoMoves);
        else if (TimesSeen(PositionKey(), add: true) >= 3) Finish(null, DcEnd.Repetition);
        else if (SinceProgress >= NoProgressLimit) Finish(null, DcEnd.NoProgress);
    }

    void Finish(int? winner, DcEnd end)
    {
        Winner = winner;
        End = end;
    }

    string PositionKey() => Key(VisibleBoard(), ToMove);

    static string Key(sbyte[] board, int toMove) => string.Create(DcRules.Cells + 1, (board, toMove), static (s, a) =>
    {
        for (int i = 0; i < a.board.Length; i++) s[i] = (char)(a.board[i] + 200);
        s[^1] = (char)('0' + a.toMove);
    });

    int TimesSeen(string key, bool add)
    {
        int n = _positions.GetValueOrDefault(key);
        if (add) _positions[key] = ++n;
        return n;
    }

    /// <summary>How often the position after this quiet move has already come up.</summary>
    public int TimesSeenAfter(DcMove move)
    {
        if (move.IsFlip) return 0;
        var b = VisibleBoard();
        b[move.To] = b[move.From];
        b[move.From] = 0;
        return TimesSeen(Key(b, 1 - ToMove), add: false);
    }

    public bool Resign(int player)
    {
        if (IsOver) return false;
        FirstColour ??= XqSide.Red;   // nothing was turned over: call the first player Red for the record
        Finish(1 - player, DcEnd.Resigned);
        Version++;
        return true;
    }

    /// <summary>"a1" style: files a–h from the left, ranks 1–4 from the bottom.</summary>
    public static string Name(int cell) => $"{(char)('a' + DcRules.Col(cell))}{DcRules.Rows - DcRules.Row(cell)}";

    public static int Parse(string name) => DcRules.CellAt(DcRules.Rows - (name[1] - '0'), name[0] - 'a');

    /// <summary>The game as text for the archive: the deal, then the moves ("a1" turned over, "a1-a2" moved, "a1xa2" took).</summary>
    public string MovesText() => $"{Deal} {string.Join(' ', _history)}".TrimEnd();

    /// <summary>
    /// Test hook: a position from four rows of eight ('.' empty, '?' face down, letters as in Xiangqi: upper
    /// case Red), with the first player to move. Face-down pieces are taken from <paramref name="hidden"/> in order.
    /// </summary>
    internal static DcGame FromRows(string rows, XqSide first, string hidden = "")
    {
        var text = rows.Replace("/", "").Replace(" ", "");
        int next = 0;
        var pieces = text.Select(c => c == '.' ? 0 : Pieces.FromFenChar(c == '?' ? hidden[next++] : c)).ToArray();
        var g = new DcGame(pieces, faceDown: false) { FirstColour = first };
        for (int i = 0; i < text.Length; i++) g._faceDown[i] = text[i] == '?';
        return g;
    }
}
