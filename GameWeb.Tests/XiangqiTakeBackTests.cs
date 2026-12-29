using GameWeb.Games.Archive;
using GameWeb.Games.Xiangqi;

namespace GameWeb.Tests;

public class XiangqiTakeBackTests
{
    static XqMove M(string s) => XqMove.Parse(s);

    sealed class CapturingArchive : IGameArchive
    {
        public List<FinishedGame> Saved { get; } = [];
        public void Save(FinishedGame game) { lock (Saved) Saved.Add(game); }
    }

    /// <summary>A game against the computer on a test clock. The computer only moves when the test ticks the room.</summary>
    static (XiangqiRoom Room, Action<double> Advance) AgainstComputer(XqRoomSettings settings)
    {
        settings.QuickPlay = true;
        settings.BotLevel = XqLevel.Beginner;
        var room = new XiangqiRoom("XQT01", settings);
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        room.Connect("host", "Host");
        room.TickNow();
        return (room, seconds =>
        {
            for (double t = 0; t < seconds; t++)
            {
                now += TimeSpan.FromSeconds(1);
                room.TickNow();
            }
        });
    }

    static async Task WaitForPlies(XiangqiRoom room, int plies)
    {
        for (int i = 0; i < 200 && room.GetView("host").History.Count < plies; i++) await Task.Delay(50);
        Assert.Equal(plies, room.GetView("host").History.Count);
    }

    [Fact]
    public void TakingBack_RestoresEverything_InRandomGames()
    {
        var rng = new Random(7);
        for (int game = 0; game < 30; game++)
        {
            var g = new XqGame();
            var twin = new XqGame();   // played without ever taking anything back
            for (int turn = 0; turn < 120 && !g.IsOver; turn++)
            {
                // A detour of a few moves, taken back again, must leave no trace.
                int detour = 0;
                for (int want = rng.Next(4); detour < want && !g.IsOver; detour++)
                    g.TryMove(g.LegalMoves()[rng.Next(g.LegalMoves().Count)]);
                if (g.IsOver)
                {
                    // A finished game can't be taken back.
                    Assert.False(g.TakeBack(1));
                    break;
                }
                int version = g.Version;
                if (detour > 0)
                {
                    Assert.True(g.TakeBack(detour));
                    Assert.True(g.Version > version);
                }
                Assert.Equal(twin.Position.ToFen(), g.Position.ToFen());
                Assert.Equal(twin.History, g.History);
                Assert.Equal(twin.RepetitionHistory(), g.RepetitionHistory());
                Assert.Equal(twin.LegalMoves().ToHashSet(), g.LegalMoves().ToHashSet());
                Assert.True(twin.MovesThatLoseByRepetition().SetEquals(g.MovesThatLoseByRepetition()));

                var move = twin.LegalMoves()[rng.Next(twin.LegalMoves().Count)];
                Assert.True(twin.TryMove(move));
                Assert.True(g.TryMove(move));
                Assert.Equal(twin.Result, g.Result);
            }
        }
    }

    [Fact]
    public void RepeatingByTakingBack_IsNotARepetition()
    {
        var g = new XqGame();
        for (int i = 0; i < 10; i++)
        {
            Assert.True(g.TryMove(M("h2e2")));
            Assert.True(g.TryMove(M("h9g7")));
            Assert.True(g.TakeBack(2));
        }
        Assert.False(g.IsOver);
        Assert.Single(g.RepetitionHistory());
    }

    [Fact]
    public async Task AfterTheComputersReply_BothMovesGo()
    {
        var (room, advance) = AgainstComputer(new XqRoomSettings { MoveSeconds = 0 });
        using var _ = room;
        var start = room.GetView("host").Board;
        Assert.False(room.GetView("host").CanTakeBack);   // nothing played yet
        Assert.False(room.TakeBack("host"));

        Assert.True(room.Move("host", M("h2e2")));
        advance(2);
        await WaitForPlies(room, 2);
        Assert.True(room.GetView("host").CanTakeBack);
        Assert.False(room.GetView("stranger").CanTakeBack);
        Assert.False(room.TakeBack("stranger"));

        Assert.True(room.TakeBack("host"));
        var view = room.GetView("host");
        Assert.Equal(start, view.Board);
        Assert.Empty(view.History);
        Assert.True(view.MyTurn);
        Assert.True(view.JustTookBack);
        Assert.True(view.MovesTakenBack);
        Assert.False(view.CanTakeBack);

        Assert.True(room.Move("host", M("b2e2")));
        Assert.False(room.GetView("host").JustTookBack);
    }

    [Fact]
    public async Task WhileTheComputerThinks_OnlyMyMoveGoes_AndItsAnswerIsDropped()
    {
        var (room, advance) = AgainstComputer(new XqRoomSettings { MoveSeconds = 0 });
        using var _ = room;
        Assert.True(room.Move("host", M("h2e2")));
        advance(2);   // the computer starts thinking
        room.TakeBack("host");
        Assert.True(room.GetView("host").MyTurn);
        await Task.Delay(1500);
        Assert.Empty(room.GetView("host").History);

        // The game carries on as normal.
        Assert.True(room.Move("host", M("b2e2")));
        advance(2);
        await WaitForPlies(room, 2);
        Assert.Equal(M("b2e2"), room.GetView("host").History[0].Move);
    }

    [Fact]
    public async Task PlayingBlack_TheComputersFirstMoveStays()
    {
        var (room, advance) = AgainstComputer(new XqRoomSettings { MoveSeconds = 0, Red = XqRedChoice.Guest });
        using var _ = room;
        advance(2);
        await WaitForPlies(room, 1);
        Assert.False(room.GetView("host").CanTakeBack);
        var first = room.GetView("host").LastMove;

        var (from, to) = room.GetView("host").MyMoves.First();
        Assert.True(room.Move("host", new XqMove(from, to[0])));
        Assert.True(room.TakeBack("host"));
        Assert.Equal(first, room.GetView("host").LastMove);
        Assert.True(room.GetView("host").MyTurn);
    }

    [Fact]
    public void Friends_CannotTakeBack()
    {
        using var room = new XiangqiRoom("XQT02", new XqRoomSettings { MoveSeconds = 0 });
        room.Connect("host", "Host");
        room.Connect("guest", "Guest");
        room.Start("host");
        room.Move("host", M("h2e2"));
        Assert.False(room.GetView("host").CanTakeBack);
        Assert.False(room.TakeBack("host"));
        Assert.Single(room.GetView("host").History);
    }

    [Fact]
    public void ADrawOffer_GoesWithTheMove_AndCannotBeRepeatedAtOnce()
    {
        var (room, _) = AgainstComputer(new XqRoomSettings { MoveSeconds = 0 });
        using var r = room;
        room.BotDrawReplyDelay = TimeSpan.FromMinutes(1);
        room.Move("host", M("h2e2"));
        Assert.True(room.OfferDraw("host"));
        Assert.True(room.TakeBack("host"));
        Assert.Null(room.GetView("host").DrawOfferBy);
        Assert.False(room.GetView("host").CanOfferDraw);
    }

    [Fact]
    public async Task TheGameClock_KeepsTheTimeIUsed()
    {
        var (room, advance) = AgainstComputer(new XqRoomSettings { ClockMinutes = 1 });
        using var _ = room;
        advance(10);
        room.Move("host", M("h2e2"));
        advance(2);
        await WaitForPlies(room, 2);
        advance(5);
        Assert.True(room.TakeBack("host"));
        Assert.Equal(45, room.GetView("host").RedClock, 1);
        advance(3);
        Assert.Equal(42, room.GetView("host").RedClock, 1);
    }

    [Fact]
    public void TheMoveTimer_StartsAgain()
    {
        var (room, advance) = AgainstComputer(new XqRoomSettings { MoveSeconds = 30 });
        using var _ = room;
        advance(20);
        room.Move("host", M("h2e2"));
        Assert.True(room.TakeBack("host"));
        Assert.Equal(30, room.GetView("host").SecondsLeft!.Value, 1);
    }

    [Fact]
    public void AGameWithATakeBack_IsSavedButNotRated_AndTheNextOneIs()
    {
        var archive = new CapturingArchive();
        var (room, _) = AgainstComputer(new XqRoomSettings { MoveSeconds = 0 });
        using var r = room;
        room.Archive = archive;
        room.Move("host", M("h2e2"));
        room.TakeBack("host");
        room.Move("host", M("b2e2"));
        room.Resign("host");
        Assert.False(room.GetView("host").CanTakeBack);
        Assert.False(room.TakeBack("host"));   // over is over

        var saved = Assert.Single(archive.Saved);
        Assert.False(saved.Rated);
        Assert.Empty(saved.BookMoves);
        Assert.Equal("b2e2", saved.Moves);

        room.Rematch("host");
        Assert.False(room.GetView("host").MovesTakenBack);
        room.Resign("host");
        Assert.True(archive.Saved[1].Rated);
    }
}
