namespace GameWeb.Games.Xiangqi.Classics;

/// <summary>What the book says Red can get with best play.</summary>
public enum XqClassicGoal { Draw, RedWins }

/// <summary>
/// A classic street endgame (江湖残局) from the Qing dynasty books: a set position that looks won for Red and isn't.
/// Red moves first against the computer or a friend, and holding the draw is already a good result.
/// </summary>
/// <param name="Key">Used in room settings and page links; don't change it.</param>
/// <param name="Lines">The books' main lines from the position, as moves such as "h2f2".</param>
public sealed record XqClassic(string Key, string Name, string Fen, string Story, string Verdict, string[] Lines)
{
    public XqClassicGoal Goal { get; init; }
    /// <summary>One of the four most famous (四大名局).</summary>
    public bool IsFamous => Story.Length > 0;

    readonly Lazy<Dictionary<ulong, List<XqMove>>> _book = new(() => BookOf(Fen, Lines));

    /// <summary>
    /// The books' moves here for the side to move (none once the game has left the books), one per line at most.
    /// Where a line goes round in a circle first, only the move that gets on with it counts: repeating can lose.
    /// </summary>
    public IReadOnlyList<XqMove> BookMoves(XqPosition position) =>
        _book.Value.TryGetValue(XqZobrist.Hash(position), out var moves) ? moves : [];

    static Dictionary<ulong, List<XqMove>> BookOf(string fen, string[] lines)
    {
        var book = new Dictionary<ulong, List<XqMove>>();
        foreach (var line in lines)
        {
            var pos = XqPosition.FromFen(fen);
            var last = new Dictionary<ulong, XqMove>();
            foreach (var move in line.Split(' ').Select(XqMove.Parse))
            {
                last[XqZobrist.Hash(pos)] = move;
                pos.Make(move);
            }
            foreach (var (hash, move) in last)
            {
                if (!book.TryGetValue(hash, out var moves)) book[hash] = moves = [];
                if (!moves.Contains(move)) moves.Add(move);
            }
        }
        return book;
    }
}

/// <summary>
/// The four famous ones, as printed in 百局象棋谱 (1801). The boards were checked against two sources, and every
/// line plays through legally from its board (see XiangqiClassicsTests).
/// </summary>
public static partial class XqClassics
{
    static readonly XqClassic[] Famous =
    [
        new("seven-stars", "Seven Stars Gathering", "4rk3/3P5/4bP3/9/9/8P/9/1p2p2C1/3p1p3/4K1RR1 w - - 0 1",
            "Each side has seven pieces, which gives it its name. It is often called the king of endgames: Red looks close to winning, but one careless move loses.",
            "The old books call it a draw.",
            [
                "h2f2 e2f2 f7f8 f9f8 g0g8 f8f9 h0h1 f1e1 h1e1 d1e1 e0e1 f2f1 e1e2 e9c9 d8c8 c9a9 g8g7 f9f8 g7g8 f8f9 g8g6 a9a2 g6f6 f9e9 f6f1 b2c2 f1d1 c2c1 d1d2 a2a4 d2d7 a4e4 e2d2 e4e0 d7d9 e9e8 d9h9 e0a0 d2e2 c1d1 h9d9 a0i0 d9f9 i0i2 f9f2 i2i4 f2f9 i4e4 e2d2 e4d4 d2e2 d4d3 f9h9 d3c3 h9d9 d1c1 d9h9 c1d1 h9d9 e8f8 d9d6 c3f3 e2d2 d1c1 d2e2 c1d1 e2d2 d1e1 d6e6 e1f1 e6h6 f3d3 d2e2 d3c3 e2d2 e7g5 c8d8 f8f7 h6g6 g5i7 g6g7 f7f8 g7i7 c3g3 i7i5 g3f3 i5e5 f1e1 d2e2",
            ]),
        new("wild-horse", "Wild Horse Ploughs the Field", "2bak4/4a4/4b4/p8/6NRR/2B6/1rP1P3P/3pB4/4p4/3K5 w - - 0 1",
            "Two chariots and a horse seem to have a forced checkmate. Black has a hidden answer, and a long fight follows. This is the 1801 board; later books took away the soldiers at the edges.",
            "The old book calls it a draw. Some later analysts think Black can win.",
            [
                "i5i9 e7g9 i9g9 e8f9 g5f7 e9e8 f7d6 e8d8 d6f7 d8e8 f7d6 e8d8 g9g8 d9e8 d6f7 d8d7 f7e5 d7d8 e5c6 d8d9 h5d5 d9e9 e2c0 b3c3 c4a2 e1d1 d0e0 c3e3 e0f0 d1e1 d5f5 e3i3 g8g0 d2d1 c6e5 d1d0 e5f7 e8f7 f5e5 f7e8 e5e1 i3f3 e1f1 d0e0 f0e0 f3f1 g0g6 a6a5 g6a6 f1f5 c0e2",
                "i5i9 e7g9 i9g9 e8f9 g5f7 e9e8 f7d6 e8d8 d6f7 d8e8 f7d6 e8d8 g9g8 d9e8 d6f7 d8d7 f7e5 d7d8 e5c6 d8d9 h5d5 d9e9 e2c0 b3c3 c4a2 e1d1 d0e0 c3e3 e0f0 e3f3 f0e0 f3h3 g8g0 h3e3 e0f0 d1e1 c6e5 d2d1 d5d1 e1d1 g0g1 e3h3 a2c4 h3h0 f0f1 h0e0 g1g5 c9e7 g5h5 d1e1 f1f2 e0c0 f2e2 e1f1 e2f2 f1g1 f2e2 c0e0 e2f2 e9d9 h5i5 e0f0 f2e2 f0e0 e2f2 e0h0 f2e2 h0h2 e2e1 h2f2 e5d3 g1f1 e1d1 f2e2 i5d5 d9e9 d5d6 e2c2 d6d4 c2c3 c4a2 c3b3 d4d5 b3b1 d1d0",
                "i5i9 e7g9 i9g9 e8f9 g5f7 e9e8 f7d6 e8d8 d6f7 d8e8 f7d6 e8d8 g9g8 d9e8 d6f7 d8d7 f7e5 d7d8 e5c6 d8d9 h5d5 d9e9 e2c0 b3c3 c4a2 e1d1 d0e0 c3e3 e0f0 d1e1 d5f5 e3h3 g8g0 d2d1 c6e5 c9e7 e5d7 e9d9 d7b6 e8d7 f5f9 d9d8 f9f5 h3h9 b6c4 e7g5 g0i0 g5i7 i0g0 d8d9 f5f6 d1d0 c4d2 h9h2 f6f1 e1f1 f0f1 h2d2 g0g4 d2d1 f1f2 d1e1 c0e2 e1e0 g4g0",
            ]),
        new("earthworm", "Earthworms Tame the Dragon", "3ak4/4a4/4b4/9/2p6/5R2P/9/9/4p1p2/5K2R w - - 0 1",
            "Red's two chariots are the dragon, and Black's humble soldiers are the earthworms that tie them down.",
            "The old books call it a draw.",
            [
                "i4i5 c5c4 i5h5 e7g9 h5g5 c4d4 g5f5 e8f9 f5e5 d9e8 e5e6 d4e4 f4f5 e4e3 e6f6 e3e2 i0h0 e9d9 f5f4 e8d7 f6e6 f9e8 e6d6 e2d2 d6d7 e8d7 f4f9 d9d8 h0h8 d7e8 h8g8 g1g0 g8g0 e8f9 g0g1 d2d1",
            ]),
        new("lone-rider", "A Thousand Miles Alone", "4k4/9/3aP3b/p8/9/6n2/2P3p2/4R4/3p1p3/4K4 w - - 0 1",
            "Red's only chariot has to hold back a horse and four soldiers on its own.",
            "The old books call it a draw.",
            [
                "e2h2 i7g9 h2h9 d1e1 e0d0 d7e8 h9g9 e8f9 e7e8 e9e8 g9g4 a6a5 g4e4 e8f8 e4f4 f8e8 f4f9 a5a4 f9f4 a4a3 f4e4 e8f8 e4e3 a3b3 e3g3 b3b2 g3g2 b2b1 g2f2 f8e8 f2f1 e1f1 d0d1",
            ]),
    ];

    public static readonly IReadOnlyList<XqClassic> All = [.. Famous, .. More()];

    /// <summary>A Monday; the featured classic changes every Monday at midnight UTC.</summary>
    static readonly DateTime FirstWeek = new(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);

    /// <summary>The classic to feature this week, going through the whole list in turn.</summary>
    public static XqClassic OfTheWeek(DateTime utc)
    {
        int week = (int)Math.Floor((utc - FirstWeek).TotalDays / 7);
        return All[(week % All.Count + All.Count) % All.Count];
    }

    public static XqClassic? Find(string? key) => All.FirstOrDefault(c => c.Key == key);
}
