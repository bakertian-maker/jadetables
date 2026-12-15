using GameWeb.Games.BigTwo;

namespace GameWeb.Tests;

/// <summary>Card helper for the tests: "3D" is 3♦, "10S" 10♠, "2H" 2♥.</summary>
static class Bt
{
    static readonly string[] Ranks = ["3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A", "2"];

    public static int C(string s)
    {
        int rank = Array.IndexOf(Ranks, s[..^1]);
        int suit = "SHCD".IndexOf(s[^1]);
        if (rank < 0 || suit < 0) throw new ArgumentException(s);
        return rank * 4 + suit;
    }

    public static List<int> Cs(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(C).ToList();

    public static BtCombo? Read(string s) => BtCombos.Read(Cs(s));
}

public class BigTwoCardTests
{
    [Fact]
    public void ThreeOfDiamondsIsLowestAndTwoOfSpadesHighest()
    {
        var all = Enumerable.Range(0, BtCards.Count).ToList();
        Assert.Equal(Bt.C("3D"), all.MinBy(BtCards.Power));
        Assert.Equal(Bt.C("2S"), all.MaxBy(BtCards.Power));
        Assert.Equal(BtCards.ThreeOfDiamonds, Bt.C("3D"));
    }

    [Fact]
    public void SuitsRankDiamondsClubsHeartsSpades()
    {
        Assert.True(BtCards.Power(Bt.C("7C")) > BtCards.Power(Bt.C("7D")));
        Assert.True(BtCards.Power(Bt.C("7H")) > BtCards.Power(Bt.C("7C")));
        Assert.True(BtCards.Power(Bt.C("7S")) > BtCards.Power(Bt.C("7H")));
        Assert.True(BtCards.Power(Bt.C("8D")) > BtCards.Power(Bt.C("7S")));
    }

    [Theory]
    [InlineData("KH", BtKind.Single)]
    [InlineData("9S 9D", BtKind.Pair)]
    [InlineData("5C 5H 5D", BtKind.Triple)]
    [InlineData("3D 4S 5H 6C 7D", BtKind.Straight)]
    [InlineData("10S JH QC KD AS", BtKind.Straight)]
    [InlineData("3H 8H 9H JH KH", BtKind.Flush)]
    [InlineData("6S 6H 6D 9C 9D", BtKind.FullHouse)]
    [InlineData("QS QH QC QD 4D", BtKind.FourOfAKind)]
    [InlineData("5C 6C 7C 8C 9C", BtKind.StraightFlush)]
    public void ReadsPlays(string cards, BtKind kind) => Assert.Equal(kind, Bt.Read(cards)!.Kind);

    [Theory]
    [InlineData("9S 10D")]
    [InlineData("5C 5H 5D 5S")]
    [InlineData("JS QH KC AD 2S")]
    [InlineData("AS 2H 3C 4D 5S")]
    [InlineData("3D 4S 5H 6C 8D")]
    [InlineData("3D 4S")]
    public void RejectsNonPlays(string cards) => Assert.Null(Bt.Read(cards));

    [Fact]
    public void PairsCompareByTheirHigherCard()
    {
        Assert.True(Bt.Read("9S 9D")!.Beats(Bt.Read("9H 9C")!));
        Assert.False(Bt.Read("9H 9C")!.Beats(Bt.Read("9S 9D")!));
        Assert.True(Bt.Read("2D 2C")!.Beats(Bt.Read("AS AH")!));
    }

    [Fact]
    public void FiveCardHandsRankByKindThenTop()
    {
        var straight = Bt.Read("10S JH QC KD AS")!;
        var flush = Bt.Read("3H 8H 9H JH KH")!;
        var fullHouse = Bt.Read("3S 3H 3D 4C 4D")!;
        var four = Bt.Read("4S 4H 4C 4D 3D")!;
        var straightFlush = Bt.Read("3C 4C 5C 6C 7C")!;
        Assert.True(flush.Beats(straight));
        Assert.True(fullHouse.Beats(flush));
        Assert.True(four.Beats(fullHouse));
        Assert.True(straightFlush.Beats(four));
        Assert.False(straight.Beats(flush));
        // Same kind: the top card decides, suit included.
        Assert.True(Bt.Read("5D 6D 7C 8H 9S")!.Beats(Bt.Read("5S 6S 7S 8H 9H")!));
        Assert.False(Bt.Read("5S 6S 7S 8H 9H")!.Beats(Bt.Read("5D 6D 7C 8H 9S")!));
        Assert.True(Bt.Read("KS KH KD 3C 3D")!.Beats(Bt.Read("QS QH QD AC AD")!));
    }

    [Fact]
    public void DifferentSizesNeverBeatEachOther()
    {
        Assert.False(Bt.Read("2S 2H")!.Beats(Bt.Read("3D")!));
        Assert.False(Bt.Read("3D 4S 5H 6C 7D")!.Beats(Bt.Read("3S 3H")!));
    }

    [Fact]
    public void FindsEveryKindOfPlayInAHand()
    {
        var plays = BtCombos.Plays(Bt.Cs("3D 4D 5D 6D 7D 7S 7H 9C"));
        Assert.Contains(plays, p => p.Kind == BtKind.StraightFlush);
        Assert.Contains(plays, p => p.Kind == BtKind.Straight);
        Assert.Contains(plays, p => p.Kind == BtKind.Triple);
        Assert.Equal(3, plays.Count(p => p.Kind == BtKind.Pair));
        var beating = BtCombos.Beating(Bt.Cs("3D 4D 5D 6D 7D 7S 7H 9C"), Bt.Read("8S 8H 8D 5C 5S")!);
        Assert.All(beating, p => Assert.Equal(BtKind.StraightFlush, p.Kind));
    }
}

public class BigTwoGameTests
{
    static BtGame Deal(string a, string b, string c, string d, int? leader = null, BtSettings? settings = null)
    {
        var g = new BtGame(settings ?? new BtSettings(), new Random(1));
        g.StartWithHands([Bt.Cs(a), Bt.Cs(b), Bt.Cs(c), Bt.Cs(d)], leader);
        return g;
    }

    static bool Play(BtGame g, int seat, string cards) => g.Apply(seat, new BtAction(BtActionType.Play, Bt.Cs(cards)));
    static bool Pass(BtGame g, int seat) => g.Apply(seat, new BtAction(BtActionType.Pass));

    [Fact]
    public void DealsThirteenEachAndThreeOfDiamondsLeads()
    {
        var g = new BtGame(new BtSettings(), new Random(5));
        g.StartMatch();
        Assert.All(g.Hands, h => Assert.Equal(13, h.Count));
        Assert.Equal(52, g.Hands.SelectMany(h => h).Distinct().Count());
        Assert.Contains(BtCards.ThreeOfDiamonds, g.Hands[g.CurrentSeat]);
        Assert.True(g.MustPlayThreeOfDiamonds);
    }

    [Fact]
    public void OpeningPlayMustIncludeThreeOfDiamonds()
    {
        var g = Deal("4S 5S", "3D 3S 9H", "6S 7S", "8S 8H");
        Assert.Equal(1, g.CurrentSeat);
        Assert.False(Play(g, 1, "9H"));
        Assert.Null(g.CheckPlay(1, Bt.Cs("9H"), out var why));
        Assert.Equal("3d", why);
        Assert.False(Pass(g, 1));
        Assert.True(Play(g, 1, "3D 3S"));
        Assert.False(g.MustPlayThreeOfDiamonds);
    }

    [Fact]
    public void ThreePassesGiveTheLeadBack()
    {
        var g = Deal("4S 5S 9D", "3D 3S 9H", "6S 7S KD", "8S 8H JD");
        Assert.True(Play(g, 1, "3D 3S"));
        Assert.True(Pass(g, 2));
        Assert.True(Play(g, 3, "8S 8H"));
        Assert.True(Pass(g, 0));
        Assert.True(Pass(g, 1));
        Assert.Equal(2, g.CurrentSeat);
        // Seat 2 passed earlier in this trick and may still pass again; after it, seat 3 leads.
        Assert.True(Pass(g, 2));
        Assert.Equal(3, g.CurrentSeat);
        Assert.Null(g.LastCombo);
        Assert.True(Play(g, 3, "JD"));
    }

    [Fact]
    public void PlayerWhoPassedMayPlayLaterInTheTrick()
    {
        var g = Deal("4S 5S 2S", "3D 6H 9H", "6S 7S KD", "8S 8H JD");
        Assert.True(Play(g, 1, "3D"));
        Assert.True(Pass(g, 2));
        Assert.True(Play(g, 3, "JD"));
        Assert.True(Play(g, 0, "2S"));
        Assert.True(Pass(g, 1));
        Assert.Equal(2, g.CurrentSeat);
        Assert.False(Play(g, 2, "KD"));   // must beat 2♠: nothing does
        Assert.True(Pass(g, 2));
        Assert.True(Pass(g, 3));
        Assert.Equal(0, g.CurrentSeat);
    }

    [Fact]
    public void NextPlayerOnOneCardMeansHighestSingle()
    {
        var g = Deal("4S 5D 9H", "3D", "6S 7S KD", "8S 8H JD", leader: 0);
        Assert.True(g.NextHasOneCard(0));
        Assert.Null(g.CheckPlay(0, Bt.Cs("4S"), out var why));
        Assert.Equal("highest", why);
        Assert.NotNull(g.CheckPlay(0, Bt.Cs("9H")));
        // The rule only limits singles.
        var g2 = Deal("4S 4D 9H", "3D", "6S 7S KD", "8S 8H JD", leader: 0);
        Assert.True(Play(g2, 0, "4S 4D"));
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(9, 9)]
    [InlineData(10, 20)]
    [InlineData(12, 24)]
    [InlineData(13, 39)]
    public void PenaltiesDoubleAtTenAndTripleAtThirteen(int left, int points) => Assert.Equal(points, BtGame.Penalty(left));

    [Fact]
    public void FirstOutWinsAndCollectsFromTheOthers()
    {
        var g = Deal("4S", "3D 3S 9H", "6S 7S", "8S 8H JD QD", leader: 0);
        Assert.True(Play(g, 0, "4S"));
        Assert.Equal(BtPhase.DealOver, g.Phase);
        var r = g.LastResult!;
        Assert.Equal(0, r.Winner);
        Assert.Equal(new[] { 9, -3, -2, -4 }, r.Changes);
        Assert.Equal(0, r.Changes.Sum());
        Assert.Equal(r.Changes, g.Scores);
    }

    [Fact]
    public void WinnerLeadsTheNextDealAndTheMatchEndsAfterItsDeals()
    {
        var g = new BtGame(new BtSettings { Deals = 2 }, new Random(3));
        g.StartWithHands([Bt.Cs("4S"), Bt.Cs("3D 3S"), Bt.Cs("6S"), Bt.Cs("8S")], leader: 0);
        Assert.True(Play(g, 0, "4S"));
        for (int s = 0; s < 4; s++) Assert.True(g.Apply(s, new BtAction(BtActionType.Ready)));
        Assert.Equal(BtPhase.Playing, g.Phase);
        Assert.Equal(0, g.CurrentSeat);
        Assert.False(g.MustPlayThreeOfDiamonds);
        Assert.Equal(2, g.DealNumber);

        // Play the second deal out with the computer.
        for (int i = 0; i < 500 && g.Phase == BtPhase.Playing; i++)
            Assert.True(g.Apply(g.CurrentSeat, BtBot.Decide(g, g.CurrentSeat, BtLevel.Medium, new Random(i))));
        Assert.Equal(BtPhase.DealOver, g.Phase);
        Assert.True(g.LastResult!.MatchOver);
        for (int s = 0; s < 4; s++) g.Apply(s, new BtAction(BtActionType.Ready));
        Assert.Equal(BtPhase.MatchOver, g.Phase);
        Assert.Contains(g.Winners, w => g.Scores[w] == g.Scores.Max());
    }

    [Theory]
    [InlineData(BtLevel.Beginner)]
    [InlineData(BtLevel.Medium)]
    [InlineData(BtLevel.Difficult)]
    public void ComputerFinishesWhenItCan(BtLevel level)
    {
        var g = Deal("3S 4H 5C 6D 7S", "3D 9H", "6S 7H", "8S 8H", leader: 0);
        var action = BtBot.Decide(g, 0, level, new Random(1));
        Assert.Equal(5, action.Cards!.Count);
    }

    [Theory]
    [InlineData(BtLevel.Beginner)]
    [InlineData(BtLevel.Medium)]
    [InlineData(BtLevel.Difficult)]
    public void ComputerPlaysWholeDealsLegally(BtLevel level)
    {
        for (int seed = 0; seed < 6; seed++)
        {
            var g = new BtGame(new BtSettings { Deals = 1 }, new Random(seed));
            g.StartMatch();
            var rng = new Random(seed);
            for (int i = 0; i < 400 && g.Phase == BtPhase.Playing; i++)
                Assert.True(g.Apply(g.CurrentSeat, BtBot.Decide(g, g.CurrentSeat, level, rng)));
            Assert.Equal(BtPhase.DealOver, g.Phase);
        }
    }
}
