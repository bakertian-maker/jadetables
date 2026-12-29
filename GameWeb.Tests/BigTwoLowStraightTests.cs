using GameWeb.Games.BigTwo;

namespace GameWeb.Tests;

/// <summary>The rule a game can choose: A-2-3-4-5 and 2-3-4-5-6 count as straights, the two lowest.</summary>
public class BigTwoLowStraightTests
{
    static BtCombo? Read(string cards) => BtCombos.Read(Bt.Cs(cards), lowStraights: true);

    [Theory]
    [InlineData("AS 2H 3C 4D 5S", BtKind.Straight)]
    [InlineData("6D 2H 3C 4D 5S", BtKind.Straight)]
    [InlineData("AH 2H 3H 4H 5H", BtKind.StraightFlush)]
    [InlineData("2C 3C 4C 5C 6C", BtKind.StraightFlush)]
    [InlineData("3D 4S 5H 6C 7D", BtKind.Straight)]
    [InlineData("AH 2H 3H 4H 6H", BtKind.Flush)]
    public void Allowed_ReadsThem(string cards, BtKind kind) => Assert.Equal(kind, Read(cards)!.Kind);

    [Theory]
    [InlineData("JS QH KC AD 2S")]
    [InlineData("KS AH 2C 3D 4S")]
    [InlineData("QS KH AC 2D 3S")]
    [InlineData("AS 2H 3C 4D 6S")]
    public void Allowed_StillNoOtherStraightsWithATwo(string cards) => Assert.Null(Read(cards));

    [Fact]
    public void NotAllowed_NothingChanges()
    {
        Assert.Null(Bt.Read("AS 2H 3C 4D 5S"));
        Assert.Null(Bt.Read("2S 3H 4C 5D 6S"));
        Assert.Equal(BtKind.Flush, Bt.Read("AH 2H 3H 4H 5H")!.Kind);
    }

    [Fact]
    public void TheyAreTheTwoLowest_AndCompareByTheirTopCard()
    {
        var ace = Read("AS 2S 3S 4S 5D")!;
        var aceHigher = Read("AD 2D 3D 4D 5C")!;
        var two = Read("2D 3H 4H 5H 6D")!;
        var three = Read("3D 4D 5D 6S 7D")!;
        Assert.True(aceHigher.Beats(ace));      // 5♣ over 5♦; the 2s and aces don't count
        Assert.True(two.Beats(aceHigher));
        Assert.True(three.Beats(two));
        Assert.False(ace.Beats(two));
        Assert.True(Read("3H 8H 9H JH KH")!.Beats(three));
        Assert.True(Read("AC 2C 3C 4C 5C")!.Beats(Read("QS QH QC QD 4D")!));
        Assert.True(Read("3D 4D 5D 6D 7D")!.Beats(Read("AC 2C 3C 4C 5C")!));
    }

    [Fact]
    public void CardsAreShownInOrder_AceOrTwoFirst()
    {
        Assert.Equal(Bt.Cs("AS 2H 3C 4D 5S"), Read("5S 3C AS 4D 2H")!.Cards);
        Assert.Equal(Bt.Cs("2H 3C 4D 5S 6D"), Read("5S 3C 6D 4D 2H")!.Cards);
    }

    /// <summary>The list of plays in a hand is every five cards that read as one, no more and no less.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void FiveCardHands_FindsEveryOneOnce(bool low)
    {
        var rng = new Random(4);
        for (int i = 0; i < 60; i++)
        {
            // Half the hands from the low cards, so the new straights come up often.
            var pack = BtCards.ShuffledPack(rng).Where(c => i % 2 == 0 || BtCards.Rank(c) is <= 3 or >= BtCards.RankAce).Take(13).ToList();
            var expected = BtCombos.Choose(pack, 5).Where(f => BtCombos.Read(f, low) is not null).Select(BtBot.MaskOf).Order().ToList();
            Assert.Equal(expected, BtCombos.FiveCardHands(pack, low).Select(p => BtBot.MaskOf(p.Cards)).Order().ToList());
        }
    }

    /// <summary>The Difficult player's fast planning knows the same straights as the full search.</summary>
    [Fact]
    public void FastPlansAreAsGoodAsTheFullSearch()
    {
        var rng = new Random(9);
        var plan = new BtExpert.Plan(lowStraights: true);
        for (int i = 0; i < 400; i++)
        {
            var hand = BtCards.ShuffledPack(rng).Where(c => i % 2 == 0 || BtCards.Rank(c) is <= 4 or >= BtCards.RankAce).Take(1 + i % BtGame.HandSize).ToList();
            ulong all = BtBot.MaskOf(hand);
            plan.Make(all);
            Assert.Equal(new BtBot.Planner(hand, BtBot.StaticControl, lowStraights: true).Cost(all), plan.Cost, 6);
            Assert.Equal(all, plan.Plays.Take(plan.Count).Aggregate(0UL, (m, p) => m | p.Cards));
        }
    }

    [Theory]
    [InlineData(BtLevel.Beginner, 200)]
    [InlineData(BtLevel.Medium, 200)]
    [InlineData(BtLevel.Difficult, 12)]
    public void ComputerPlayers_FinishDeals(BtLevel level, int deals)
    {
        int low = 0;
        for (int seed = 0; seed < deals; seed++)
        {
            var rng = new Random(seed);
            var g = new BtGame(new BtSettings { Deals = 1, LowStraights = true }, new Random(seed));
            g.StartMatch();
            for (int step = 0; step < 400 && g.Phase == BtPhase.Playing; step++)
            {
                Assert.True(g.Apply(g.CurrentSeat, BtBot.Decide(g, g.CurrentSeat, level, rng)));
                if (g.LastCombo is { Kind: BtKind.Straight or BtKind.StraightFlush } s && s.Cards.Any(c => BtCards.Rank(c) == BtCards.RankTwo)) low++;
            }
            Assert.Equal(BtPhase.DealOver, g.Phase);
            Assert.Equal(0, g.Scores.Sum());
        }
        if (level == BtLevel.Medium) Assert.True(low > 0, "the computer never used the new straights");
    }

    [Fact]
    public void Game_AcceptsThemOnlyWhenAllowed()
    {
        foreach (bool allowed in new[] { true, false })
        {
            var g = new BtGame(new BtSettings { LowStraights = allowed }, new Random(1));
            g.StartWithHands([Bt.Cs("AS 2H 3C 4D 5S KD"), Bt.Cs("3S 4S 5C 6S 7S 8S"), Bt.Cs("9S 9H"), Bt.Cs("10S 10H")], leader: 0);
            Assert.Equal(allowed, g.Apply(0, new BtAction(BtActionType.Play, Bt.Cs("AS 2H 3C 4D 5S"))));
            if (allowed) Assert.True(g.Apply(1, new BtAction(BtActionType.Play, Bt.Cs("3S 4S 5C 6S 7S"))));
        }
    }

    [Fact]
    public void Room_PassesTheRuleOn()
    {
        using var room = new BtRoom("BTLOW", new BtRoomSettings { QuickPlay = true, TurnSeconds = 0, LowStraights = true });
        room.Connect("me", "Me");
        Assert.True(room.GetView("me").Settings.LowStraights);
    }
}
