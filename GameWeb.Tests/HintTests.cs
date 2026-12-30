using GameWeb.Games.BigTwo;
using GameWeb.Games.DouDizhu;
using GameWeb.Games.Rooms;
using GameWeb.Games.RunFast;
using GameWeb.Games.TienLen;
using GameWeb.Games.Tractor;
using GameWeb.Games.Xiangqi;

namespace GameWeb.Tests;

/// <summary>Hints at the table: what the best computer player would do in the player's place.</summary>
public class HintTests
{
    /// <summary>Runs a room on a test clock until the check says stop. The computers move as the clock is ticked.</summary>
    static void Run(Room room, Func<bool> stop)
    {
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        for (int i = 0; i < 600 && !stop(); i++)
        {
            now += TimeSpan.FromSeconds(1);
            room.TickNow();
        }
    }

    [Fact]
    public void BigTwo_HintsAreLegal_OnlyForThePlayerToMove_AndCanBeFollowedToTheEnd()
    {
        using var room = new BtRoom("HNT01", new BtRoomSettings { QuickPlay = true, TurnSeconds = 0 });
        room.Connect("me", "Me");
        int followed = 0;
        Run(room, () =>
        {
            var view = room.GetView("me");
            var hint = room.Hint("me");
            Assert.Null(room.Hint("someone-else"));
            Assert.Equal(view.MyTurn && view.Phase == BtPhase.Playing, hint is not null);
            if (hint is not null)
            {
                Assert.Equal(hint.Cards ?? [], room.Hint("me")!.Cards ?? []);
                Assert.True(room.Act("me", hint), hint.ToString());
                followed++;
            }
            return view.Phase == BtPhase.DealOver;
        });
        Assert.Equal(BtPhase.DealOver, room.GetView("me").Phase);
        Assert.True(followed > 0);
    }

    [Fact]
    public void TienLen_HintsAreLegal_OnlyForThePlayerToMove_AndCanBeFollowedToTheEnd()
    {
        // A hand such as four 2s wins as soon as it is dealt, and then there is nothing to ask a hint for: deal again.
        using var room = Enumerable.Range(0, 20).Select(_ =>
        {
            var r = new TlRoom("HNT04", new TlRoomSettings { QuickPlay = true, TurnSeconds = 0 });
            r.Connect("me", "Me");
            return r;
        }).First(r => r.GetView("me").Phase == TlPhase.Playing);
        int followed = 0;
        Run(room, () =>
        {
            var view = room.GetView("me");
            var hint = room.Hint("me");
            Assert.Null(room.Hint("someone-else"));
            Assert.Equal(view.MyTurn && view.Phase == TlPhase.Playing, hint is not null);
            if (hint is not null)
            {
                Assert.Equal(hint.Cards ?? [], room.Hint("me")!.Cards ?? []);
                Assert.True(room.Act("me", hint), hint.ToString());
                followed++;
            }
            return view.Phase == TlPhase.DealOver;
        });
        Assert.Equal(TlPhase.DealOver, room.GetView("me").Phase);
        Assert.True(followed > 0);
    }

    [Fact]
    public void RunFast_HintsAreLegal_OnlyForThePlayerToMove_AndCanBeFollowedToTheEnd()
    {
        using var room = new RfRoom("HNT05", new RfRoomSettings { QuickPlay = true, TurnSeconds = 0 });
        room.Connect("me", "Me");
        int followed = 0;
        Run(room, () =>
        {
            var view = room.GetView("me");
            var hint = room.Hint("me");
            Assert.Null(room.Hint("someone-else"));
            Assert.Equal(view.MyTurn && view.Phase == RfPhase.Playing, hint is not null);
            if (hint is not null)
            {
                Assert.Equal(hint.Cards ?? [], room.Hint("me")!.Cards ?? []);
                Assert.True(room.Act("me", hint), hint.ToString());
                followed++;
            }
            return view.Phase == RfPhase.DealOver;
        });
        Assert.Equal(RfPhase.DealOver, room.GetView("me").Phase);
        Assert.True(followed > 0);
    }

    [Fact]
    public void DouDizhu_HintsAreLegal_OnlyForThePlayerToMove_AndCanBeFollowedToTheEnd()
    {
        using var room = new DdzRoom("HNT02", new DdzRoomSettings { QuickPlay = true, TurnSeconds = 0 });
        room.Connect("me", "Me");
        int followed = 0;
        Run(room, () =>
        {
            var view = room.GetView("me");
            if (view.Phase == DdzPhase.Bidding)
            {
                Assert.Null(room.Hint("me"));   // hints are for playing cards
                if (view.MyTurn) room.Act("me", new DdzAction(DdzActionType.Bid, view.AllowedBids.Max()));
                return false;
            }
            var hint = room.Hint("me");
            Assert.Null(room.Hint("someone-else"));
            Assert.Equal(view.MyTurn && view.Phase == DdzPhase.Playing, hint is not null);
            if (hint is not null)
            {
                Assert.Equal(hint.Cards ?? [], room.Hint("me")!.Cards ?? []);
                Assert.True(room.Act("me", hint), hint.ToString());
                followed++;
            }
            return view.Phase == DdzPhase.HandOver;
        });
        Assert.Equal(DdzPhase.HandOver, room.GetView("me").Phase);
        Assert.True(followed > 0);
    }

    [Fact]
    public void Tractor_HintsAreOnlyForThePlayerToMove_AndCanBeFollowedToTheEnd()
    {
        using var room = new TrRoom("HNT06", new TrRoomSettings { QuickPlay = true, TurnSeconds = 0 });
        room.Connect("me", "Me");
        int followed = 0;
        Run(room, () =>
        {
            var view = room.GetView("me");
            if (view.Phase == TrPhase.Bidding)
            {
                Assert.Null(room.Hints("me"));   // hints are for burying and playing
                if (view.MyTurn) room.Act("me", view.MyDeclareOptions is [var first, ..] ? new TrAction(TrActionType.Declare, first.Cards) : new TrAction(TrActionType.Pass));
                return false;
            }
            var hints = room.Hints("me");
            Assert.Null(room.Hints("someone-else"));
            Assert.Equal(view.MyTurn, hints is not null);
            if (hints is not null)
            {
                Assert.Equal(hints[0], room.Hints("me")![0]);
                Assert.True(room.Act("me", new TrAction(view.Phase == TrPhase.Burying ? TrActionType.Bury : TrActionType.Play, hints[0])));
                followed++;
            }
            return view.Phase == TrPhase.DealOver;
        });
        Assert.Equal(TrPhase.DealOver, room.GetView("me").Phase);
        Assert.True(followed > 0);
    }

    [Fact]
    public void Xiangqi_AskingTwice_GivesTheSameMove_AndANewPositionANewOne()
    {
        using var room = new XiangqiRoom("HNT03", new XqRoomSettings { MoveSeconds = 0 });
        room.Connect("host", "Host");
        room.Connect("guest", "Guest");
        room.Start("host");
        var first = room.Hint("host");
        Assert.NotNull(first);
        var asked = System.Diagnostics.Stopwatch.StartNew();
        Assert.Equal(first, room.Hint("host"));
        Assert.True(asked.ElapsedMilliseconds < 500, "the second answer should not need another search");
        Assert.Null(room.Hint("guest"));

        Assert.True(room.Move("host", first!.Value));
        Assert.Null(room.Hint("host"));
        var reply = room.Hint("guest");
        Assert.NotNull(reply);
        Assert.True(room.Move("guest", reply!.Value));
    }
}
