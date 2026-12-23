using System.Collections.Immutable;

namespace GameWeb.Games.Checkers;

public enum CcEnd { None, Home, Resigned, MoveLimit }

public readonly record struct CcMove(int From, int To);

/// <summary>
/// The star board: 121 holes, a hexagon with six points of ten. A hole's position is three numbers that add
/// up to 0 (hexagonal coordinates). Points are numbered clockwise on screen from 0 at the bottom; the one
/// opposite point p is p + 3.
/// </summary>
public static class CcBoard
{
    public const int Cells = 121, Marbles = 10, Points = 6;

    public readonly record struct Hole(int X, int Y, int Z);

    /// <summary>Holes row by row from the top.</summary>
    public static readonly ImmutableArray<Hole> Holes = [.. MakeHoles()];

    static IEnumerable<Hole> MakeHoles()
    {
        for (int z = -8; z <= 8; z++)
            for (int x = -8; x <= 8; x++)
            {
                int y = -x - z;
                if ((x >= -4 && y >= -4 && z >= -4) || (x <= 4 && y <= 4 && z <= 4)) yield return new(x, y, z);
            }
    }

    static readonly Dictionary<Hole, int> Index = Holes.Select((h, i) => (h, i)).ToDictionary(p => p.h, p => p.i);

    static int IndexOf(int x, int y, int z) => Index.GetValueOrDefault(new(x, y, z), -1);

    /// <summary>The six neighbours of each hole, -1 where the board ends. Direction d is opposite d ^ 1.</summary>
    public static readonly int[][] Next = [.. Holes.Select(h => new[]
    {
        IndexOf(h.X + 1, h.Y - 1, h.Z), IndexOf(h.X - 1, h.Y + 1, h.Z),
        IndexOf(h.X + 1, h.Y, h.Z - 1), IndexOf(h.X - 1, h.Y, h.Z + 1),
        IndexOf(h.X, h.Y + 1, h.Z - 1), IndexOf(h.X, h.Y - 1, h.Z + 1),
    })];

    /// <summary>Where each hole goes when the board turns a sixth clockwise: point p to point p + 1.</summary>
    static readonly int[] Turned = [.. Holes.Select(h => IndexOf(-h.Z, -h.X, -h.Y))];

    public static int Turn(int cell, int sixths)
    {
        for (int i = 0; i < sixths; i++) cell = Turned[cell];
        return cell;
    }

    /// <summary>Which point of the star a hole is in, or -1 for the middle.</summary>
    public static readonly ImmutableArray<int> PointOf = [.. Holes.Select(h =>
        h.Z > 4 ? 0 : h.X < -4 ? 1 : h.Y > 4 ? 2 : h.Z < -4 ? 3 : h.X > 4 ? 4 : h.Y < -4 ? 5 : -1)];

    public static readonly int[][] PointCells = [.. Enumerable.Range(0, Points).Select(p =>
        Enumerable.Range(0, Cells).Where(c => PointOf[c] == p).ToArray())];

    public static int Opposite(int point) => (point + 3) % Points;

    /// <summary>Steps from each hole to the far tip of the point a player starting at point p is heading for.</summary>
    public static readonly int[][] ToTip = [.. Enumerable.Range(0, Points).Select(p =>
    {
        int tip = PointCells[Opposite(p)].Single(c => Next[c].Count(n => n < 0) == 4);
        return Enumerable.Range(0, Cells).Select(c => Distance(c, tip)).ToArray();
    })];

    public static int Distance(int a, int b)
    {
        var (p, q) = (Holes[a], Holes[b]);
        return Math.Max(Math.Abs(p.X - q.X), Math.Max(Math.Abs(p.Y - q.Y), Math.Abs(p.Z - q.Z)));
    }

    /// <summary>The points in use for a number of players, in turn order (clockwise).</summary>
    public static int[] PointsFor(int players) => players switch
    {
        2 => [0, 3],
        3 => [0, 2, 4],
        4 => [0, 1, 3, 4],
        6 => [0, 1, 2, 3, 4, 5],
        _ => throw new ArgumentOutOfRangeException(nameof(players)),
    };

    /// <summary>
    /// May a marble of the player from this point end its move there? Not in someone else's point (it may jump
    /// through), and a marble that has reached the far point stays in it.
    /// </summary>
    public static bool CanStop(int point, int from, int to)
    {
        int goal = Opposite(point), at = PointOf[to];
        return PointOf[from] == goal ? at == goal : at < 0 || at == point || at == goal;
    }

    /// <summary>
    /// Every hole the marble can end on, by one step or any number of jumps. <paramref name="cameFrom"/>, if
    /// given, gets the hole before each one reached (for showing the route). The board isn't changed.
    /// </summary>
    public static int Destinations(ReadOnlySpan<sbyte> board, int point, int from, Span<int> found, int[]? cameFrom = null)
    {
        int n = 0;
        foreach (var next in Next[from])
            if (next >= 0 && board[next] == 0 && CanStop(point, from, next))
            {
                found[n++] = next;
                if (cameFrom is not null) cameFrom[next] = from;
            }
        Span<bool> seen = stackalloc bool[Cells];
        Span<int> queue = stackalloc int[Cells];
        int head = 0, tail = 0;
        queue[tail++] = from;
        seen[from] = true;
        while (head < tail)
        {
            int at = queue[head++];
            var around = Next[at];
            for (int d = 0; d < 6; d++)
            {
                int over = around[d];
                if (over < 0 || board[over] == 0 || over == from) continue;   // it can't jump over itself
                int land = Next[over][d];
                if (land < 0 || board[land] != 0 || seen[land]) continue;
                seen[land] = true;
                queue[tail++] = land;
                if (cameFrom is not null) cameFrom[land] = at;
                if (CanStop(point, from, land)) found[n++] = land;
            }
        }
        return n;
    }
}

/// <summary>
/// One game of Chinese Checkers (跳棋) for 2, 3, 4 or 6 players, ten marbles each. The first to fill the
/// opposite point wins, and the others are placed by how far they still have to go. No timers or I/O.
/// </summary>
public sealed class CcGame
{
    /// <summary>Turns each before the game is stopped and the player closest to home wins.</summary>
    public const int TurnLimit = 200;
    /// <summary>The steps from the tip to all ten holes of a point: the least a player can have left.</summary>
    const int FilledDistance = 20;

    readonly sbyte[] _board = new sbyte[CcBoard.Cells];
    readonly List<string> _history = [];
    readonly CcMove?[] _lastBy;

    public CcGame(int players)
    {
        Points = CcBoard.PointsFor(players);
        _lastBy = new CcMove?[players];
        for (int p = 0; p < players; p++)
            foreach (var c in CcBoard.PointCells[Points[p]]) _board[c] = (sbyte)(p + 1);
    }

    /// <summary>Test hook: any position, with player + 1 on each hole.</summary>
    internal CcGame(int players, sbyte[] board, int toMove)
    {
        Points = CcBoard.PointsFor(players);
        _lastBy = new CcMove?[players];
        board.CopyTo(_board, 0);
        ToMove = toMove;
    }

    public int Players => Points.Length;
    /// <summary>The point each player starts from.</summary>
    public int[] Points { get; }
    /// <summary>0 empty, or player + 1.</summary>
    public ReadOnlySpan<sbyte> Board => _board;
    public int ToMove { get; private set; }
    /// <summary>The winning player; null while playing, and if the move limit found two equally close.</summary>
    public int? Winner { get; private set; }
    public CcEnd End { get; private set; }
    public bool IsOver => End != CcEnd.None;
    /// <summary>The last move's holes, start to finish, with every landing place between.</summary>
    public IReadOnlyList<int> LastPath { get; private set; } = [];
    public int MoveCount => _history.Count;
    /// <summary>Changes on every move (used for timers and hints).</summary>
    public int Version { get; private set; }

    public CcMove? LastMoveBy(int player) => _lastBy[player];

    public List<int> Destinations(int from)
    {
        if (IsOver || _board[from] != ToMove + 1) return [];
        Span<int> found = stackalloc int[CcBoard.Cells + 6];
        return [.. found[..CcBoard.Destinations(_board, Points[ToMove], from, found)]];
    }

    public List<CcMove> LegalMoves() =>
        [.. Enumerable.Range(0, CcBoard.Cells).SelectMany(c => Destinations(c).Select(to => new CcMove(c, to)))];

    public bool Play(int player, CcMove move)
    {
        if (player != ToMove || !Destinations(move.From).Contains(move.To)) return false;
        LastPath = Route(move);
        _board[move.To] = _board[move.From];
        _board[move.From] = 0;
        _lastBy[player] = move;
        _history.Add($"{move.From}-{move.To}");
        Version++;

        // The mover first: a player going back into their own point could also fill it for the one heading there.
        for (int i = 0; i < Players; i++)
            if (IsHome((player + i) % Players))
            {
                Finish((player + i) % Players, CcEnd.Home);
                return true;
            }
        if (MoveCount >= TurnLimit * Players)
        {
            StopAtLimit();
            return true;
        }
        // Someone who can't move misses the turn.
        for (int i = 1; i <= Players; i++)
        {
            ToMove = (player + i) % Players;
            if (LegalMoves().Count > 0) return true;
        }
        StopAtLimit();
        return true;
    }

    List<int> Route(CcMove move)
    {
        var cameFrom = new int[CcBoard.Cells];
        Span<int> found = stackalloc int[CcBoard.Cells + 6];
        CcBoard.Destinations(_board, Points[ToMove], move.From, found, cameFrom);
        var route = new List<int> { move.To };
        while (route[^1] != move.From) route.Add(cameFrom[route[^1]]);
        route.Reverse();
        return route;
    }

    /// <summary>
    /// The far point is full and at least one marble in it is theirs. (Otherwise a player who leaves marbles
    /// behind could stop the other from ever winning.)
    /// </summary>
    bool IsHome(int player)
    {
        bool mine = false;
        foreach (var c in CcBoard.PointCells[CcBoard.Opposite(Points[player])])
        {
            if (_board[c] == 0) return false;
            mine |= _board[c] == player + 1;
        }
        return mine;
    }

    public int MarblesHome(int player) =>
        CcBoard.PointCells[CcBoard.Opposite(Points[player])].Count(c => _board[c] == player + 1);

    /// <summary>The fewest single steps that would bring every marble home.</summary>
    public int StepsLeft(int player)
    {
        int sum = -FilledDistance;
        for (int c = 0; c < CcBoard.Cells; c++)
            if (_board[c] == player + 1) sum += CcBoard.ToTip[Points[player]][c];
        return sum;
    }

    /// <summary>Each player's result as a number, higher is better: 0 for the winner, otherwise minus the steps left.</summary>
    public int[] Scores() => [.. Enumerable.Range(0, Players).Select(p => p == Winner ? 0 : -Math.Max(1, StepsLeft(p)))];

    void StopAtLimit()
    {
        var left = Enumerable.Range(0, Players).Select(StepsLeft).ToArray();
        int best = left.Min();
        Finish(left.Count(s => s == best) == 1 ? Array.IndexOf(left, best) : null, CcEnd.MoveLimit);
    }

    void Finish(int? winner, CcEnd end)
    {
        Winner = winner;
        End = end;
    }

    /// <summary>Only for two players: with more, someone who leaves is played by the computer.</summary>
    public bool Resign(int player)
    {
        if (IsOver || Players != 2) return false;
        Finish(1 - player, CcEnd.Resigned);
        Version++;
        return true;
    }

    /// <summary>The moves as text for the archive: hole numbers (0–120, row by row from the top), "from-to".</summary>
    public string MovesText() => string.Join(' ', _history);
}
