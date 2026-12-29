using GameWeb.Games.DouDizhu;

namespace GameWeb.Tests;

/// <summary>The two rules a room can choose: calling and robbing the landlord, and doubling before the play.</summary>
public class DouDizhuRobbingTests
{
    static readonly DdzAction Yes = new(DdzActionType.Bid, 1), No = new(DdzActionType.Pass), Double = new(DdzActionType.Double);

    static DdzGame NewGame(int seed, bool robbing = true, bool doubling = false, int hands = 1)
    {
        var g = new DdzGame(new DdzSettings { Hands = hands, Robbing = robbing, Doubling = doubling }, new Random(seed));
        g.StartMatch();
        return g;
    }

    /// <summary>Everyone's answers in turn: c = call or rob, - = don't. Then who is the landlord (counted from the first player), and how often it was robbed.</summary>
    [Theory]
    [InlineData("c--", 0, 0)]     // called, nobody robs: the caller isn't asked again
    [InlineData("cc--", 1, 1)]    // robbed, third player passes, the caller lets it go
    [InlineData("cc-c", 0, 2)]    // ... or robs it back
    [InlineData("c-c-", 2, 1)]
    [InlineData("ccc-", 2, 2)]
    [InlineData("cccc", 0, 3)]
    [InlineData("-c-", 1, 0)]     // the first player declined, so can't rob
    [InlineData("-cc-", 2, 1)]
    [InlineData("-ccc", 1, 2)]
    [InlineData("--c", 2, 0)]     // nobody left to rob it
    public void CallAndRob_LastToCallOrRobIsTheLandlord(string answers, int landlord, int robs)
    {
        var g = NewGame(2);
        int first = g.CurrentSeat;
        foreach (char c in answers)
        {
            Assert.Equal(DdzPhase.Bidding, g.Phase);
            Assert.Equal([1], g.AllowedBids(g.CurrentSeat));
            Assert.True(g.Apply(g.CurrentSeat, c == 'c' ? Yes : No));
        }
        Assert.Equal(DdzPhase.Playing, g.Phase);
        Assert.Equal((first + landlord) % 3, g.Landlord);
        Assert.Equal(g.Landlord, g.CurrentSeat);
        Assert.True(g.IsLeading(g.Landlord));
        Assert.Equal(-1, g.LastSeat);
        Assert.Equal(20, g.Hands[g.Landlord].Count);
        Assert.Equal(1, g.Bid);
        Assert.Equal(robs, g.Robs);
        Assert.Equal(1 << robs, g.Multiplier);
    }

    [Fact]
    public void NobodyCalling_DealsAgain()
    {
        var g = NewGame(4);
        int first = g.CurrentSeat;
        for (int i = 0; i < 3; i++) Assert.True(g.Apply(g.CurrentSeat, No));
        Assert.Equal(DdzPhase.Bidding, g.Phase);
        Assert.Equal((first + 1) % 3, g.CurrentSeat);
        Assert.All(g.Bids, b => Assert.Null(b));
        Assert.Equal(2, g.DealCount);
    }

    [Fact]
    public void Robbing_RefusesPointBidsAndPlayersOutOfTurn()
    {
        var g = NewGame(5);
        Assert.False(g.Apply(g.CurrentSeat, new DdzAction(DdzActionType.Bid, 3)));
        Assert.False(g.Apply((g.CurrentSeat + 1) % 3, Yes));
        Assert.False(g.Apply(g.CurrentSeat, Double));
    }

    [Fact]
    public void Doubling_FarmersThenLandlord_ThenTheLandlordLeads()
    {
        var g = NewGame(6, robbing: false, doubling: true);
        int lord = g.CurrentSeat;
        g.Apply(lord, new DdzAction(DdzActionType.Bid, 3));
        Assert.Equal(DdzPhase.Doubling, g.Phase);
        Assert.Equal(20, g.Hands[lord].Count);
        Assert.False(g.Apply(lord, Double));                 // the farmers decide first
        Assert.True(g.Apply((lord + 1) % 3, Double));
        Assert.True(g.Apply((lord + 2) % 3, No));
        Assert.Equal(DdzPhase.Doubling, g.Phase);
        Assert.True(g.Apply(lord, Double));
        Assert.Equal(DdzPhase.Playing, g.Phase);
        Assert.True(g.IsLeading(lord));
        Assert.Equal(1, g.Multiplier);                       // players' own doubling is counted in the result
    }

    [Theory]
    [InlineData(false, false, false, 1, 1)]
    [InlineData(true, false, false, 2, 1)]
    [InlineData(false, false, true, 2, 2)]
    [InlineData(true, false, true, 4, 2)]
    [InlineData(true, true, true, 4, 4)]
    public void Doubling_CountsBetweenEachFarmerAndTheLandlord(bool right, bool left, bool landlord, int rightTimes, int leftTimes)
    {
        for (int seed = 1; seed <= 12; seed++)
        {
            var g = NewGame(seed, robbing: true, doubling: true);
            int lord = g.CurrentSeat;
            g.Apply(lord, Yes);
            g.Apply(g.CurrentSeat, No);
            g.Apply(g.CurrentSeat, No);
            foreach (bool d in new[] { right, left, landlord }) Assert.True(g.Apply(g.CurrentSeat, d ? Double : No));
            while (g.Phase == DdzPhase.Playing) Assert.True(g.Apply(g.CurrentSeat, DdzBot.Decide(g, g.CurrentSeat)));
            var r = g.LastResult!;
            int sign = r.LandlordWon ? -1 : 1;
            Assert.Equal(sign * r.Points * rightTimes, r.Changes[(lord + 1) % 3]);
            Assert.Equal(sign * r.Points * leftTimes, r.Changes[(lord + 2) % 3]);
            Assert.Equal(0, r.Changes.Sum());
        }
    }

    [Theory]
    [InlineData(DdzLevel.Beginner, 40, true)]
    [InlineData(DdzLevel.Medium, 40, true)]
    [InlineData(DdzLevel.Medium, 20, false)]
    [InlineData(DdzLevel.Difficult, 2, true)]
    public void ComputerPlayers_FinishMatches(DdzLevel level, int matches, bool robbing)
    {
        for (int seed = 0; seed < matches; seed++)
        {
            var rng = new Random(seed);
            var g = NewGame(seed, robbing, doubling: true, hands: 3);
            for (int step = 0; step < 3000 && g.Phase != DdzPhase.MatchOver; step++)
            {
                int seat = g.Phase == DdzPhase.HandOver ? Array.IndexOf(g.Ready, false) : g.CurrentSeat;
                Assert.True(g.Apply(seat, DdzBot.Decide(g, seat, level, rng)));
            }
            Assert.Equal(DdzPhase.MatchOver, g.Phase);
            Assert.Equal(0, g.Scores.Sum());
        }
    }

    [Fact]
    public void RunningOutOfTime_NeverCallsRobsOrDoubles()
    {
        var g = NewGame(8, doubling: true);
        g.Apply(g.CurrentSeat, Yes);
        while (g.Phase is DdzPhase.Bidding or DdzPhase.Doubling) Assert.True(g.Apply(g.CurrentSeat, g.AutoAction(g.CurrentSeat)));
        Assert.Equal(0, g.Robs);
        Assert.All(g.Doubled, d => Assert.False(d));
    }

    [Fact]
    public void SecondHand_StartsWithNothingRobbedOrDoubled()
    {
        var g = NewGame(9, doubling: true, hands: 2);
        while (g.Phase == DdzPhase.Bidding) g.Apply(g.CurrentSeat, Yes);
        while (g.Phase == DdzPhase.Doubling) g.Apply(g.CurrentSeat, Double);
        while (g.Phase == DdzPhase.Playing) g.Apply(g.CurrentSeat, DdzBot.Decide(g, g.CurrentSeat));
        Assert.Equal(3, g.LastResult!.Robs);
        Assert.Equal([0, 1, 2], g.LastResult.Doubled);
        for (int s = 0; s < 3; s++) g.Apply(s, new DdzAction(DdzActionType.Ready));
        Assert.Equal(2, g.HandNumber);
        Assert.Equal(1, g.Multiplier);
        Assert.All(g.Doubled, d => Assert.Null(d));
    }

    [Fact]
    public void Room_PassesTheRulesOn_AndHidesTheThreeCardsUntilThereIsALandlord()
    {
        using var room = new DdzRoom("DDZ30", new DdzRoomSettings { QuickPlay = true, TurnSeconds = 0, Robbing = true, Doubling = true });
        room.Connect("me", "Me");
        var view = room.GetView("me");
        Assert.True(view.Settings.Robbing);
        Assert.Null(view.Bottom);
        if (view.MyTurn)
        {
            Assert.Equal([1], view.AllowedBids);
            Assert.True(room.Act("me", Yes));
            Assert.Equal(1, room.GetView("me").Bid);
        }
    }

    [Fact]
    public void WithoutTheChoices_NothingChanges()
    {
        var g = NewGame(10, robbing: false);
        g.Apply(g.CurrentSeat, new DdzAction(DdzActionType.Bid, 3));
        Assert.Equal(DdzPhase.Playing, g.Phase);
        Assert.False(g.Apply(g.CurrentSeat, Double));
    }
}
