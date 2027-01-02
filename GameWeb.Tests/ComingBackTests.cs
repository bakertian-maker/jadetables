using GameWeb.Games.Checkers;
using GameWeb.Games.DouDizhu;
using GameWeb.Games.Rooms;
using GameWeb.Games.ThreeKingdoms;
using GameWeb.Games.Xiangqi;

namespace GameWeb.Tests;

/// <summary>A player who was away for a while finds the game as it was left, with the same time to think.</summary>
public class ComingBackTests
{
    [Fact]
    public void ThreeKingdoms() => StandsStill(
        new TkRoom("BACK1", new TkRoomSettings { QuickPlay = true, TurnSeconds = 30 }, new Random(3)),
        r => r.GetView("me").MyMove, r => r.GetView("me").SecondsLeft, r => r.GetView("me").Version);

    [Fact]
    public void Checkers() => StandsStill(
        new CcRoom("BACK2", new CcRoomSettings { QuickPlay = true, TurnSeconds = 30 }),
        r => r.GetView("me").MyTurn, r => r.GetView("me").SecondsLeft, r => r.GetView("me").Version);

    [Fact]
    public void DouDizhu() => StandsStill(
        new DdzRoom("BACK3", new DdzRoomSettings { QuickPlay = true, TurnSeconds = 30 }),
        r => r.GetView("me").MyTurn, r => r.GetView("me").SecondsLeft, r => r.GetView("me").PhaseVersion);

    [Fact]
    public void XiangqiWithAClock()
    {
        var now = DateTime.UtcNow;
        using var room = new XiangqiRoom("BACK4", new XqRoomSettings { QuickPlay = true, ClockMinutes = 10, Red = XqRedChoice.Host }) { Clock = () => now };
        room.Connect("me", "Me");
        now += TimeSpan.FromSeconds(20);
        room.TickNow();
        double before = room.GetView("me").RedClock;
        room.Disconnect("me");
        now += TimeSpan.FromMinutes(90);
        room.TickNow();
        room.Connect("me", "Me");
        Assert.Equal(before, room.GetView("me").RedClock, 1.0);
        room.TickNow();
        Assert.False(room.IsFinished);
        Assert.Equal(before, room.GetView("me").RedClock, 1.0);
    }

    static void StandsStill<T>(T room, Func<T, bool> myMove, Func<T, double?> left, Func<T, int> version) where T : Room
    {
        using var _ = room;
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        room.Connect("me", "Me");
        for (int i = 0; i < 5000 && !myMove(room); i++) Pass(0.2);
        Assert.True(myMove(room));
        Pass(12);
        var (time, state) = (left(room), version(room));
        Assert.InRange(time!.Value, 10, 20);

        room.Disconnect("me");
        for (int i = 0; i < 10; i++) Pass(540);
        Assert.Equal(JoinOutcome.Rejoined, room.Connect("me", "Me"));
        Assert.Equal(time.Value, left(room)!.Value, 1.0);
        Pass(0.2);
        Assert.Equal(state, version(room));
        Assert.Equal(time.Value, left(room)!.Value, 1.0);

        // And from now on the time runs again.
        Pass(5);
        Assert.Equal(time.Value - 5, left(room)!.Value, 1.0);

        void Pass(double seconds)
        {
            now += TimeSpan.FromSeconds(seconds);
            room.TickNow();
        }
    }
}
