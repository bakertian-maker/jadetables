using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;
using GameWeb.Games.Xiangqi;
using GameWeb.Games.Xiangqi.Classics;

namespace GameWeb.Tests;

public class XiangqiClassicsTests
{
    public static TheoryData<string> Keys => new(XqClassics.All.Select(c => c.Key));

    /// <summary>A line may stop before the game is over, but may never end against the verdict.</summary>
    static void AssertVerdict(XqClassic classic, XqGame game) =>
        Assert.True(game.Result == XqResult.Ongoing || game.Result == (classic.Goal == XqClassicGoal.Draw ? XqResult.Draw : XqResult.RedWins),
            $"{classic.Key}: {game.Result} {game.Reason}");

    [Fact]
    public void KeysAndBoards_AreAllDifferent()
    {
        Assert.Equal(22, XqClassics.All.Count);
        Assert.Equal(22, XqClassics.All.Select(c => c.Key).Distinct().Count());
        Assert.Equal(22, XqClassics.All.Select(c => c.Fen).Distinct().Count());
        Assert.Equal(4, XqClassics.All.Count(c => c.IsFamous));
        Assert.Contains(XqClassics.All, c => c.Goal == XqClassicGoal.RedWins);
    }

    [Fact]
    public void ClassicOfTheWeek_ChangesOnMondays_AndGoesThroughThemAll()
    {
        var monday = new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc);
        Assert.Equal("seven-stars", XqClassics.OfTheWeek(monday).Key);
        Assert.Equal(XqClassics.OfTheWeek(monday), XqClassics.OfTheWeek(monday.AddDays(7).AddSeconds(-1)));
        Assert.NotEqual(XqClassics.OfTheWeek(monday), XqClassics.OfTheWeek(monday.AddDays(7)));
        Assert.Equal(22, Enumerable.Range(0, 22).Select(w => XqClassics.OfTheWeek(monday.AddDays(7 * w)).Key).Distinct().Count());
        Assert.Equal(XqClassics.All[^1], XqClassics.OfTheWeek(monday.AddDays(-1)));   // the days before the first Monday work too
    }

    [Fact]
    public void Progress_TicksWinsAndGoodDraws_AndSurvivesTheBrowser()
    {
        var progress = new XqClassicProgress();
        var draw = Classic("seven-stars");
        var win = Classic("eight-immortals");
        Assert.False(progress.Record(draw, XqResult.BlackWins));
        Assert.False(progress.Record(win, XqResult.Draw));      // Red can do better there
        Assert.True(progress.Record(draw, XqResult.Draw));
        Assert.False(progress.IsWon("seven-stars"));
        Assert.True(progress.Record(draw, XqResult.RedWins));
        Assert.False(progress.Record(draw, XqResult.Draw));     // a win is never lost again
        Assert.True(progress.Record(win, XqResult.RedWins));

        var read = XqClassicProgress.Parse(progress.ToString());
        Assert.Equal(2, read.Count);
        Assert.True(read.IsWon("seven-stars"));
        Assert.Equal(0, XqClassicProgress.Parse("nonsense,no-such:w,seven-stars:x,:").Count);
        Assert.Equal(0, XqClassicProgress.Parse(null).Count);
    }

    static XqClassic Classic(string key) => XqClassics.Find(key)!;

    [Theory, MemberData(nameof(Keys))]
    public void Board_IsLegal_AndRedMovesFirst(string key)
    {
        var pos = XqPosition.FromFen(Classic(key).Fen);
        Assert.Equal(XqSide.Red, pos.SideToMove);
        Assert.False(pos.InCheck(XqSide.Red));
        Assert.False(pos.InCheck(XqSide.Black));
        Assert.Equal(Classic(key).Fen, pos.ToFen());
    }

    [Theory, MemberData(nameof(Keys))]
    public void BookLines_PlayThrough_WithNobodyLosing(string key)
    {
        foreach (var line in Classic(key).Lines)
        {
            var game = new XqGame(Classic(key).Fen);
            foreach (var move in line.Split(' ').Select(XqMove.Parse))
            {
                Assert.NotEmpty(Classic(key).BookMoves(game.Position));
                Assert.True(game.TryMove(move), $"{key}: {move} at {game.Position.ToFen()}");
            }
            AssertVerdict(Classic(key), game);
        }
    }

    [Theory, MemberData(nameof(Keys))]
    public void FollowingTheHints_NeverGoesRoundInCircles(string key)
    {
        // Hints play the first book move; Black may answer with any of its book moves.
        for (int seed = 0; seed < 10; seed++)
        {
            var rng = new Random(seed);
            var game = new XqGame(Classic(key).Fen);
            while (!game.IsOver && Classic(key).BookMoves(game.Position) is { Count: > 0 } moves)
            {
                Assert.True(game.TryMove(game.SideToMove == XqSide.Red ? moves[0] : moves[rng.Next(moves.Count)]));
                Assert.True(game.History.Count <= 120);
            }
            AssertVerdict(Classic(key), game);
            Assert.True(game.History.Count >= 11, $"{key}: left the book after {game.History.Count}");
        }
    }

    sealed class CapturingArchive : IGameArchive
    {
        public int Saved;
        public void Save(FinishedGame game) => Saved++;
    }

    static XiangqiRoom Quick(string key, IGameArchive? archive = null)
    {
        var room = new XiangqiRoom("XQC01", new XqRoomSettings { Classic = key, QuickPlay = true, MoveSeconds = 0, BotLevel = XqLevel.Difficult });
        if (archive is not null) room.Archive = archive;
        room.Connect("host", "Host");
        return room;
    }

    [Theory, MemberData(nameof(Keys))]
    public async Task Computer_AnswersFromTheBook_AndHintsDoToo(string key)
    {
        using var room = Quick(key);
        var classic = Classic(key);
        Assert.Equal(XqPosition.FromFen(classic.Fen).BoardCopy(), room.GetView("host").Board);
        Assert.Equal(XqSide.Red, room.GetView("host").MySide);

        var hint = room.Hint("host");
        Assert.Equal(XqMove.Parse(classic.Lines[0][..4]), hint);
        Assert.True(room.Move("host", hint!.Value));
        for (int i = 0; i < 100 && room.GetView("host").History.Count < 2; i++) await Task.Delay(100);
        Assert.Equal(XqMove.Parse(classic.Lines[0].Split(' ')[1]), room.GetView("host").LastMove);
    }

    [Fact]
    public void ClassicGames_AreNotSaved_AndStartAgainFromTheSameSide()
    {
        var archive = new CapturingArchive();
        using var room = Quick("seven-stars", archive);
        Assert.True(room.Resign("host"));
        Assert.Equal(0, archive.Saved);
        Assert.True(room.Rematch("host"));
        Assert.Equal(XqSide.Red, room.GetView("host").MySide);
        Assert.Equal(XqPosition.FromFen(Classic("seven-stars").Fen).BoardCopy(), room.GetView("host").Board);
    }

    [Fact]
    public void Friends_SwapSides_WhenTheyPlayAgain()
    {
        using var room = new XiangqiRoom("XQC02", new XqRoomSettings { Classic = "earthworm", MoveSeconds = 0 });
        room.Connect("host", "Host");
        room.Connect("guest", "Guest");
        Assert.True(room.Start("host"));
        Assert.True(room.Resign("host"));
        Assert.True(room.Rematch("guest"));
        Assert.Equal(XqSide.Black, room.GetView("host").MySide);
    }

    [Fact]
    public async Task Computer_WontAgreeADrawAtTheStart()
    {
        // Black is far behind in pieces, which in a full game would make the computer accept at once.
        using var room = Quick("earthworm");
        room.BotDrawReplyDelay = TimeSpan.Zero;
        Assert.True(room.OfferDraw("host"));
        for (int i = 0; i < 100 && room.GetView("host").DrawOfferBy is not null; i++) await Task.Delay(50);
        Assert.True(room.GetView("host").MyDrawDeclined);
        Assert.False(room.GetView("host").IsOver);
    }

    [Theory]
    [InlineData(-900, 10, false)]
    [InlineData(-900, 40, true)]
    [InlineData(100, 60, true)]
    [InlineData(500, 60, false)]
    public void Computer_ClassicDrawPolicy(int score, int plies, bool accepts) =>
        Assert.Equal(accepts, XqBot.AcceptsClassicDraw(score, plies));
}
