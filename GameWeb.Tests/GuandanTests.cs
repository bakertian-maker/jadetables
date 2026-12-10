using GameWeb.Games.Guandan;

namespace GameWeb.Tests;

/// <summary>Cards written as value + suit ("5H", "10S", "AD"), or SJ / BJ for the jokers; "#2" picks the second pack.</summary>
static class Gd
{
    static readonly string Suits = "SHCD";

    public static int C(string s)
    {
        int deck = 0;
        if (s.EndsWith("#2")) { deck = 1; s = s[..^2]; }
        if (s == "SJ") return deck * 54 + 52;
        if (s == "BJ") return deck * 54 + 53;
        int suit = Suits.IndexOf(s[^1]);
        var v = s[..^1] switch { "J" => 11, "Q" => 12, "K" => 13, "A" => 14, var x => int.Parse(x) };
        int rank = v == 2 ? 12 : v - 3;
        return deck * 54 + rank * 4 + suit;
    }

    public static List<int> Cs(string s) => s.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(C).ToList();

    public static GdCombo? Read(string s, int level = 2, GdCombo? last = null) => GdCombos.Read(Cs(s), level, last);
}

public class GuandanCardTests
{
    [Fact]
    public void Values_AndTheLevelRanksBelowTheJokers()
    {
        Assert.Equal(14, GdCards.Value(Gd.C("AS")));
        Assert.Equal(2, GdCards.Value(Gd.C("2D")));
        Assert.Equal(GdCards.BigJoker, GdCards.Value(Gd.C("BJ#2")));
        Assert.Equal(15, GdCards.Order(5, level: 5));
        Assert.True(GdCards.IsWild(Gd.C("5H"), 5));
        Assert.False(GdCards.IsWild(Gd.C("5S"), 5));
        Assert.True(Gd.Read("5S", level: 5)!.Rank > Gd.Read("AS", level: 5)!.Rank);
    }

    [Theory]
    [InlineData("7S", GdKind.Single)]
    [InlineData("7S 7D", GdKind.Pair)]
    [InlineData("7S 2H", GdKind.Pair)]             // the wild heart 2 pairs with anything at level 2
    [InlineData("7S 7D 7C", GdKind.Triple)]
    [InlineData("7S 7D 7C 9S 9H", GdKind.FullHouse)]
    [InlineData("7S 7D 7C SJ SJ#2", GdKind.FullHouse)]
    [InlineData("AS 2S 3D 4C 5C", GdKind.Straight)]
    [InlineData("10S JD QC KC AH", GdKind.Straight)]
    [InlineData("3S 3D 4C 4S 5D 5H", GdKind.Tube)]
    [InlineData("KS KD KC AS AD AH", GdKind.Plate)]
    [InlineData("8S 8D 8C 8H", GdKind.Bomb)]
    [InlineData("8S 8D 8C 2H 2H#2", GdKind.Bomb)]   // three eights and both wild hearts: a five-card bomb
    [InlineData("3H 4H 5H 6H 7H", GdKind.StraightFlush)]
    [InlineData("SJ SJ#2 BJ BJ#2", GdKind.JokerBomb)]
    public void Reads(string cards, GdKind kind)
    {
        Assert.Equal(kind, Gd.Read(cards)!.Kind);
    }

    [Theory]
    [InlineData("7S 8D")]
    [InlineData("SJ BJ")]
    [InlineData("2S 3S 4S 5S")]                     // straights are exactly five
    [InlineData("JS QD KC AS 2D")]                  // no wrapping round from A to 2
    [InlineData("7S 7D 7C SJ BJ")]
    public void NotAPlay(string cards)
    {
        Assert.Null(Gd.Read(cards, level: 9));
    }

    [Fact]
    public void Straights_AceLowIsLowest_AceHighIsHighest()
    {
        Assert.Equal(5, Gd.Read("AS 2S 3D 4C 5C")!.Rank);
        Assert.Equal(14, Gd.Read("10S JD QC KC AH")!.Rank);
    }

    [Fact]
    public void Bombs_RankBySizeThenValue_WithTheStraightFlushBetweenFiveAndSix()
    {
        var four = Gd.Read("9S 9D 9C 9H")!;
        var fourHigher = Gd.Read("KS KD KC KH")!;
        var five = Gd.Read("3S 3D 3C 3H 3S#2")!;
        var flush = Gd.Read("4S 5S 6S 7S 8S")!;
        var six = Gd.Read("4S 4D 4C 4H 4S#2 4D#2")!;
        var jokers = Gd.Read("SJ SJ#2 BJ BJ#2")!;
        Assert.True(GdCombos.Beats(fourHigher, four));
        Assert.True(GdCombos.Beats(five, fourHigher));
        Assert.True(GdCombos.Beats(flush, five));
        Assert.True(GdCombos.Beats(six, flush));
        Assert.True(GdCombos.Beats(jokers, six));
        Assert.True(GdCombos.Beats(four, Gd.Read("AS AD")!));
        Assert.False(GdCombos.Beats(Gd.Read("BJ")!, four));
    }

    [Fact]
    public void SameKindAndSize_ToBeat()
    {
        var straight = Gd.Read("3S 4D 5C 6C 7H")!;
        Assert.NotNull(Gd.Read("4S 5D 6C 7C 8H", last: straight));
        Assert.Null(Gd.Read("4S 4D", last: straight));
        Assert.Null(Gd.Read("2S 3D 4C 5C 6H", last: straight));
    }

    [Fact]
    public void WildCards_CompleteStraightsAndFlushes()
    {
        // Level 10: the heart 10 fills the gap.
        Assert.Equal(GdKind.Straight, Gd.Read("4S 5D 6C 10H 8S", level: 10)!.Kind);
        Assert.Equal(GdKind.StraightFlush, Gd.Read("4S 5S 6S 10H 8S", level: 10)!.Kind);
    }

    [Fact]
    public void Plays_FindsWhatAHandCanDo()
    {
        var hand = Gd.Cs("3S 3D 3C 4S 4D 5S 6S 7S 2H BJ BJ#2");
        var plays = GdCombos.Plays(hand, level: 2);
        Assert.Contains(plays, p => p.Kind == GdKind.Pair && p.Rank == GdCards.BigJoker);
        Assert.Contains(plays, p => p.Kind == GdKind.Straight && p.Rank == 7);
        Assert.Contains(plays, p => p.Kind == GdKind.StraightFlush);        // 3S 4S 5S 6S 7S
        Assert.Contains(plays, p => p.Kind == GdKind.Bomb && p.Cards.Count == 4);   // three 3s and the wild
        Assert.Contains(plays, p => p.Kind == GdKind.FullHouse);
        Assert.All(plays, p => Assert.NotNull(GdCombos.Read(p.Cards, 2)));
    }
}

public class GuandanGameTests
{
    static GdGame Start(string[] hands, int leader = 0, int[]? levels = null, int declarer = 0)
    {
        var g = new GdGame(new GdSettings());
        g.StartWithHands(hands.Select(Gd.Cs).ToArray(), leader, levels, declarer);
        return g;
    }

    static GdAction Play(string cards) => new(GdActionType.Play, Gd.Cs(cards));
    static readonly GdAction Pass = new(GdActionType.Pass);

    [Fact]
    public void Deal_GivesEveryone27()
    {
        var g = new GdGame(new GdSettings(), new Random(4));
        g.StartMatch();
        Assert.Equal(GdPhase.Playing, g.Phase);
        Assert.All(g.Hands, h => Assert.Equal(27, h.Count));
        Assert.Equal(108, g.Hands.SelectMany(h => h).Distinct().Count());
    }

    [Fact]
    public void WhenAPlayerGoesOutAndEveryonePasses_TheirPartnerLeads()
    {
        var g = Start(["9S", "3S 4S", "5S 6S", "7S 8S"], leader: 0);
        Assert.True(g.Apply(0, Play("9S")));          // seat 0 is out
        Assert.Contains(0, g.FinishOrder);
        Assert.True(g.Apply(1, Pass));
        Assert.True(g.Apply(2, Pass));
        Assert.True(g.Apply(3, Pass));
        Assert.Equal(2, g.CurrentSeat);               // 接风: the partner leads
        Assert.Null(g.LastCombo);
    }

    [Fact]
    public void FirstAndSecondOut_GoesUpThree()
    {
        var g = Start(["9S", "3S 4S", "10S", "5S 6S"], leader: 0);
        Assert.True(g.Apply(0, Play("9S")));
        Assert.True(g.Apply(1, Pass));
        Assert.True(g.Apply(2, Play("10S")));         // seat 2 beats and goes out: both of team 0 are out
        Assert.Equal(GdPhase.RoundOver, g.Phase);
        var r = g.LastResult!;
        Assert.Equal(0, r.WinningTeam);
        Assert.Equal(3, r.Gain);
        Assert.Equal(5, g.Levels[0]);
        Assert.Equal(0, g.DeclarerTeam);
    }

    [Fact]
    public void WinningAtTheTarget_WithPartnerNotLast_WinsTheMatch()
    {
        var g = new GdGame(new GdSettings { TargetLevel = 14 });
        g.StartWithHands(new[] { "9S", "3S 4S", "10S", "5S 6S" }.Select(Gd.Cs).ToArray(), 0, levels: [14, 9], declarer: 0);
        g.Apply(0, Play("9S"));
        g.Apply(1, Pass);
        g.Apply(2, Play("10S"));
        Assert.True(g.LastResult!.MatchWon);
        Assert.Equal(0, g.Winner);
        for (int s = 0; s < 4; s++) g.Apply(s, new GdAction(GdActionType.Ready));
        Assert.Equal(GdPhase.MatchOver, g.Phase);
    }

    [Fact]
    public void NextRound_StartsWithTribute_AndTheWinnerGivesACardBack()
    {
        var g = new GdGame(new GdSettings(), new Random(11));
        g.StartWithHands(new[] { "9S", "3S 4S", "10S", "5S 6S" }.Select(Gd.Cs).ToArray(), 0);
        g.Apply(0, Play("9S"));
        g.Apply(1, Pass);
        g.Apply(2, Play("10S"));
        for (int s = 0; s < 4; s++) g.Apply(s, new GdAction(GdActionType.Ready));
        // Double down: seats 1 and 3 pay, unless they hold both big jokers between them.
        if (g.AntiTribute)
        {
            Assert.Equal(GdPhase.Playing, g.Phase);
            Assert.Equal(0, g.CurrentSeat);
            return;
        }
        Assert.Equal(GdPhase.Tribute, g.Phase);
        Assert.Equal(2, g.Tributes.Count);
        Assert.All(g.Tributes, t => Assert.True(t.From % 2 == 1 && t.To % 2 == 0));
        Assert.Equal(28, g.Hands[0].Count);
        foreach (var t in g.Tributes.ToList())
        {
            var back = g.ReturnChoices(t.To)[0];
            Assert.True(GdCards.Value(back) <= 10);
            Assert.True(g.Apply(t.To, new GdAction(GdActionType.ReturnTribute, [back])));
        }
        Assert.Equal(GdPhase.Playing, g.Phase);
        Assert.All(g.Hands, h => Assert.Equal(27, h.Count));
        Assert.Equal(g.Tributes[0].From, g.CurrentSeat);   // the bigger tribute's payer leads
    }
}
