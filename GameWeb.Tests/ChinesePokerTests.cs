using GameWeb.Games.Archive;
using GameWeb.Games.BigTwo;
using GameWeb.Games.ChinesePoker;

namespace GameWeb.Tests;

/// <summary>Uses the card names of <see cref="Bt"/>: "3D" is 3♦, "10S" 10♠.</summary>
static class Cp
{
    public static int V(string cards) => CpHands.Value(Bt.Cs(cards));
    public static CpLayout L(string front, string middle, string back) => new(Bt.Cs(front), Bt.Cs(middle), Bt.Cs(back));
    public static CpShown S(string front, string middle, string back) => new(L(front, middle, back), CpSpecial.None);
    public static CpAction Confirm(CpLayout l) => new(CpActionType.Confirm, l);

    /// <summary>Four hands without special ones, and their owners' suggested arrangements.</summary>
    public static CpGame Game(int seed = 1, int rounds = 5)
    {
        var g = new CpGame(new CpSettings { Rounds = rounds, Specials = false }, new Random(seed));
        g.StartMatch();
        return g;
    }
}

public class ChinesePokerHandTests
{
    [Theory]
    [InlineData("2D 5S 9H JC KD", CpKind.HighCard)]
    [InlineData("2D 2S 9H JC KD", CpKind.Pair)]
    [InlineData("2D 2S 9H 9C KD", CpKind.TwoPairs)]
    [InlineData("2D 2S 2H 9C KD", CpKind.Triple)]
    [InlineData("AD 2S 3H 4C 5D", CpKind.Straight)]
    [InlineData("10D JS QH KC AD", CpKind.Straight)]
    [InlineData("2H 5H 9H JH KH", CpKind.Flush)]
    [InlineData("2D 2S 2H KC KD", CpKind.FullHouse)]
    [InlineData("2D 2S 2H 2C KD", CpKind.FourOfAKind)]
    [InlineData("AH 2H 3H 4H 5H", CpKind.StraightFlush)]
    [InlineData("JD QS KH AC 2D", CpKind.HighCard)]
    [InlineData("QH KH AH", CpKind.HighCard)]
    [InlineData("7H 7S AH", CpKind.Pair)]
    [InlineData("7H 7S 7D", CpKind.Triple)]
    public void ReadsHands(string cards, CpKind kind) => Assert.Equal(kind, CpHands.Kind(Cp.V(cards)));

    [Fact]
    public void KindsRankInOrder()
    {
        int[] values = [Cp.V("9D JS QH KC AD"), Cp.V("2D 2S 3H 4C 5D"), Cp.V("2D 2S 3H 3C 4D"), Cp.V("2D 2S 2H 3C 4D"), Cp.V("AD 2S 3H 4C 5D"),
            Cp.V("2H 3H 4H 5H 7H"), Cp.V("2D 2S 2H 3C 3D"), Cp.V("2D 2S 2H 2C 3D"), Cp.V("AH 2H 3H 4H 5H")];
        Assert.Equal(values.Order(), values);
        Assert.Equal(values.Length, values.Distinct().Count());
    }

    [Theory]
    [InlineData("2D 3S 4H 5C 6D", "AD 2S 3H 4C 5D")]     // A-2-3-4-5 is the lowest straight
    [InlineData("10D JS QH KC AD", "9D 10S JH QC KD")]
    [InlineData("3D 3S 3H 2C 2D", "2S 2H 2C AC AD")]     // full houses go by the three
    [InlineData("9D 9S 4H 4C 5D", "9H 9C 4S 4D 3D")]     // then the odd card
    [InlineData("KH KS 3D", "QH QS AD")]
    [InlineData("KH KS 4D 3C 2C", "KD KC 4S")]           // same pair and card: the five-card hand has more
    [InlineData("AH 9H 5H 3H 2H", "KS QS JS 10S 8S")]
    public void HigherBeatsLower(string high, string low) => Assert.True(Cp.V(high) > Cp.V(low));

    [Fact]
    public void SuitsNeverBreakTies() => Assert.Equal(Cp.V("KS KH 9S 5S 3D"), Cp.V("KD KC 9H 5C 3C"));

    [Theory]
    [InlineData(0, "7H 7S 7D", 3)]
    [InlineData(0, "AH AS 7D", 1)]
    [InlineData(1, "2D 2S 2H KC KD", 2)]
    [InlineData(1, "2D 2S 2H 2C KD", 8)]
    [InlineData(1, "AH 2H 3H 4H 5H", 10)]
    [InlineData(1, "2H 5H 9H JH KH", 1)]
    [InlineData(2, "2D 2S 2H KC KD", 1)]
    [InlineData(2, "2D 2S 2H 2C KD", 4)]
    [InlineData(2, "AH 2H 3H 4H 5H", 5)]
    public void StrongRowsAreWorthMore(int row, string cards, int points) => Assert.Equal(points, CpHands.RowPoints(row, Cp.V(cards)));

    [Theory]
    [InlineData("2S 3H 4D 5C 6S 7H 8D 9C 10S JH QD KC AS", CpSpecial.Dragon)]
    [InlineData("2S 3S 4S 5S 6S 7S 8S 9S 10S JS QS KS AS", CpSpecial.PureDragon)]
    [InlineData("2S 2H 4D 4C 6S 6H 8D 8C 10S 10H QD QC AS", CpSpecial.SixPairs)]
    [InlineData("2S 2H 2D 2C 6S 6H 8D 8C 10S 10H QD QC AS", CpSpecial.SixPairs)]
    [InlineData("2S 2H 2D 4C 4S 6H 6D 8C 8S 10H 10D QC QS", CpSpecial.SixPairs)]
    [InlineData("2S 5S 9S 2H 3H 7H 9H KH 4D 5D 8D JD KD", CpSpecial.ThreeFlushes)]
    [InlineData("2S 5S 9S 2H 3H 7H 9H KH 4H 5H 8H JH QH", CpSpecial.ThreeFlushes)]
    [InlineData("AS 2H 3D AC 2S 3H 4D 5C 9S 10H JD QC KS", CpSpecial.ThreeStraights)]
    [InlineData("QS KH AD 3C 4S 5H 6D 7C 3S 4H 5D 6C 7S", CpSpecial.ThreeStraights)]
    [InlineData("KS AH 2D 3C 4S 5H 6D 7C 3S 4H 5D 6C 7S", CpSpecial.None)]
    [InlineData("2S 5H 9D JC JS 3H 3D 8C KS KH 6D 4C AS", CpSpecial.None)]
    public void FindsSpecialHands(string cards, CpSpecial special)
    {
        var hand = Bt.Cs(cards);
        Assert.Equal(special, CpHands.FindSpecial(hand, out var shown));
        if (special == CpSpecial.None) Assert.Null(shown);
        else
        {
            Assert.Equal(hand.Order(), shown!.All.Order());
            Assert.Equal((3, 5, 5), (shown.Front.Count, shown.Middle.Count, shown.Back.Count));
        }
    }
}

public class ChinesePokerGameTests
{
    static readonly CpShown Strong = Cp.S("KS KH 7D", "AS AH 9D 9C 4S", "10S JH QD KC AD");
    static readonly CpShown Weak = Cp.S("QS QH 7C", "AC 6S 6H 5D 3C", "2S 2H 2D 8C 4H");

    [Fact]
    public void WinningAllThreeRowsAddsThreePoints()
    {
        var duel = CpGame.Compare(Strong, Weak);
        Assert.Equal([1, 1, 1], duel.Rows);
        Assert.Equal((1, 6), (duel.Sweep, duel.Points));
        var back = CpGame.Compare(Weak, Strong);
        Assert.Equal((-1, -6), (back.Sweep, back.Points));
    }

    [Fact]
    public void AnEqualRowIsWorthNothingAndStopsASweep()
    {
        var same = Cp.S("KD KC 7S", "AC 6S 6H 5D 3C", "2S 2H 2D 8C 4H");
        var duel = CpGame.Compare(Strong, same);
        Assert.Equal([0, 1, 1], duel.Rows);
        Assert.Equal((0, 2), (duel.Sweep, duel.Points));
    }

    [Fact]
    public void OnlyTheWinnersHandSetsTheRowsPoints()
    {
        // Full house in the middle (2) loses to four of a kind (8); three of a kind in front takes 3.
        var a = Cp.S("7S 7H 7D", "2S 2H 2D KC KD", "3S 3H 3D 3C 4D");
        var b = Cp.S("AS AH 9D", "5S 5H 5D 5C 8D", "6S 7C 8C 9C 10C");
        Assert.Equal([3, -8, 4], CpGame.Compare(a, b).Rows);
        Assert.Equal(-1, CpGame.Compare(a, b).Points);
    }

    [Fact]
    public void SpecialHandsCollectInsteadOfComparing()
    {
        var six = Strong with { Special = CpSpecial.SixPairs };
        var flushes = Strong with { Special = CpSpecial.ThreeFlushes };
        var dragon = Strong with { Special = CpSpecial.Dragon };
        Assert.Equal(3, CpGame.Compare(six, Weak).Points);
        Assert.Equal(-13, CpGame.Compare(six, dragon).Points);
        Assert.Equal(0, CpGame.Compare(six, flushes).Points);
        Assert.Equal(0, CpGame.Compare(six, Weak).Sweep);
    }

    [Fact]
    public void RefusesLayoutsThatBreakTheOrderOrUseOtherCards()
    {
        var g = Cp.Game();
        var good = CpBot.Suggest(g.Hands[0])[0];
        Assert.False(g.Apply(0, Cp.Confirm(good with { Middle = good.Back, Back = good.Middle })));
        Assert.False(g.Apply(0, Cp.Confirm(CpBot.Suggest(g.Hands[1])[0])));
        Assert.False(g.Apply(0, Cp.Confirm(good with { Front = [good.Front[0], good.Front[0], good.Front[1]] })));
        Assert.False(g.Apply(0, Cp.Confirm(new CpLayout(good.Back, good.Middle, good.Front))));
        Assert.False(g.Apply(0, new CpAction(CpActionType.Confirm)));
        Assert.False(g.Apply(0, new CpAction(CpActionType.Declare)));
        Assert.True(g.Apply(0, Cp.Confirm(good)));
        Assert.False(g.Apply(0, Cp.Confirm(good)));
    }

    [Fact]
    public void RoundEndsWhenEveryoneHasArrangedAndPointsAddUpToZero()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var g = Cp.Game(seed);
            for (int s = 0; s < 4; s++)
            {
                Assert.Equal(CpPhase.Arranging, g.Phase);
                Assert.True(g.Apply(s, Cp.Confirm(CpBot.Suggest(g.Hands[s])[0])));
            }
            Assert.Equal(CpPhase.Showdown, g.Phase);
            var r = g.LastResult!;
            Assert.Equal(0, r.Changes.Sum());
            Assert.Equal(r.Changes, g.Scores);
            for (int a = 0; a < 4; a++)
                Assert.Equal(r.Changes[a], r.Duels[a].Sum(d => d?.Points ?? 0));
        }
    }

    [Fact]
    public void ASpecialHandMayBeDeclaredOrPlayedNormally()
    {
        List<int>[] hands =
        [
            Bt.Cs("2S 2H 4D 4C 6S 6H 8D 8C 10S 10H QD QC AS"),
            Bt.Cs("2D 2C 4S 4H 6D 6C 8S 8H 10D 10C QS QH AH"),
            Bt.Cs("3S 3H 3D 5S 5H 7S 7H 9S 9H JS KS KH AD"),
            Bt.Cs("3C 5D 5C 7D 7C 9D 9C JH JD JC KD KC AC"),
        ];
        var g = new CpGame(new CpSettings());
        g.StartWithHands(hands);
        Assert.Equal(CpSpecial.SixPairs, g.Specials[0]);
        Assert.True(g.Apply(0, new CpAction(CpActionType.Declare)));
        Assert.True(g.Apply(1, Cp.Confirm(CpBot.Suggest(g.Hands[1])[0])));
        Assert.True(g.Apply(2, Cp.Confirm(CpBot.Suggest(g.Hands[2])[0])));
        Assert.True(g.Apply(3, Cp.Confirm(CpBot.Suggest(g.Hands[3])[0])));
        Assert.Equal(9, g.LastResult!.Changes[0]);

        var off = new CpGame(new CpSettings { Specials = false });
        off.StartWithHands(hands);
        Assert.False(off.Apply(0, new CpAction(CpActionType.Declare)));
    }

    [Theory]
    [InlineData(CpLevel.Beginner)]
    [InlineData(CpLevel.Medium)]
    [InlineData(CpLevel.Difficult)]
    public void ComputerPlaysWholeMatchesLegally(CpLevel level)
    {
        for (int seed = 0; seed < 4; seed++)
        {
            var g = new CpGame(new CpSettings { Rounds = 5 }, new Random(seed));
            g.StartMatch();
            for (int i = 0; i < 40; i++)
                Assert.True(g.Apply(i % 4, CpBot.Decide(g, i % 4, level)));
            Assert.Equal(CpPhase.MatchOver, g.Phase);
            Assert.Equal(5, g.RoundNumber);
            Assert.All(g.Winners, w => Assert.Equal(g.Scores.Max(), g.Scores[w]));
        }
    }

    [Fact]
    public void SuggestionsAreLegalAndDifferent()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var hand = BtCards.ShuffledPack(new Random(seed)).GetRange(0, 13);
            var all = CpBot.Suggest(hand);
            Assert.NotEmpty(all);
            Assert.All(all, l => Assert.True(l.IsValid && l.All.Order().SequenceEqual(hand.Order())));
            Assert.Equal(all.Count, all.Select(l => (CpHands.Kind(CpHands.Value(l.Front)), CpHands.Kind(CpHands.Value(l.Middle)), CpHands.Kind(CpHands.Value(l.Back)))).Distinct().Count());
        }
    }

    [Fact]
    public void RunningOutOfTimeUsesTheUnconfirmedArrangement()
    {
        var g = Cp.Game();
        var second = CpBot.Suggest(g.Hands[0])[^1];
        Assert.True(g.Apply(0, new CpAction(CpActionType.Draft, second)));
        Assert.False(g.HasArranged(0));
        Assert.Same(second, g.AutoAction(0).Layout);
        Assert.True(g.Accepts(1, g.AutoAction(1).Layout));
    }

    [Fact]
    public void SomeSpecialHandsAreWorthMoreInRows()
    {
        // Six pairs, but with two fours of a kind: 8 points in the middle and 4 at the back.
        var fours = Bt.Cs("KS KH KD KC QS QH QD QC 7S 7H 4D 4C 3S");
        Assert.Equal(CpSpecial.SixPairs, CpHands.FindSpecial(fours, out _));
        Assert.False(CpBot.WorthDeclaring(fours, CpSpecial.SixPairs));
        var plain = Bt.Cs("2S 2H 4D 4C 6S 6H 8D 8C 10S 10H QD QC AS");
        Assert.True(CpBot.WorthDeclaring(plain, CpSpecial.SixPairs));

        var g = new CpGame(new CpSettings());
        var rest = Enumerable.Range(0, 52).Except(fours).ToList();
        g.StartWithHands([fours, rest[..13], rest[13..26], rest[26..]]);
        Assert.Equal(CpActionType.Confirm, CpBot.Decide(g, 0, CpLevel.Difficult).Type);
        Assert.Equal(CpActionType.Declare, CpBot.Decide(g, 0, CpLevel.Medium).Type);
        // Running out of time does the better thing too.
        Assert.Equal(CpActionType.Confirm, g.AutoAction(0).Type);
        Assert.True(g.Apply(0, g.AutoAction(0)));
        Assert.Equal(CpKind.FourOfAKind, CpHands.Kind(g.ShownBy(0)!.Values[1]));
    }

    [Fact]
    public void TheFirstSuggestionIsWhatDifficultWouldDo()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var hand = BtCards.ShuffledPack(new Random(seed)).GetRange(0, 13);
            Assert.Equal(CpBot.Arrange(hand, CpLevel.Difficult).All, CpBot.Suggest(hand)[0].All);
        }
    }

    [Trait("Category", "Strength")]
    [Fact]
    public void EachLevelBeatsTheOneBelow()
    {
        foreach (var (strong, weak) in new[] { (CpLevel.Medium, CpLevel.Beginner), (CpLevel.Difficult, CpLevel.Medium) })
        {
            int total = 0;
            for (int i = 0; i < 100; i++)
            {
                var g = new CpGame(new CpSettings { Rounds = 10 }, new Random(i));
                g.StartMatch();
                while (g.Phase != CpPhase.MatchOver)
                    for (int s = 0; s < 4; s++) g.Apply(s, CpBot.Decide(g, s, s == i % 4 ? strong : weak));
                total += g.Scores[i % 4];
            }
            Assert.True(total > 500, $"{strong} scored {total / 1000.0} a round against {weak}");
        }
    }
}

public class ChinesePokerRoomTests
{
    sealed class Saved : IGameArchive
    {
        public List<FinishedGame> Games { get; } = [];
        public void Save(FinishedGame game) => Games.Add(game);
    }

    static (CpRoom Room, Action<double> Advance) Quick(CpRoomSettings settings)
    {
        var room = new CpRoom("TEST1", settings);
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        settings.QuickPlay = true;
        room.Connect("me", "Ann");
        return (room, seconds => { now = now.AddSeconds(seconds); room.TickNow(); });
    }

    [Fact]
    public void OthersCardsStayHiddenUntilTheShowdown()
    {
        var (room, advance) = Quick(new CpRoomSettings { TurnSeconds = 0 });
        using var _ = room;
        advance(0);
        advance(10);
        var view = room.GetView("me");
        Assert.Equal(CpPhase.Arranging, view.Phase);
        Assert.Equal(3, view.Seats.Count(s => s.Arranged));
        Assert.Null(view.Result);
        Assert.Equal(13, view.MyHand.Count);
        Assert.Empty(room.GetView("stranger").MyHand);

        Assert.True(room.Act("me", Cp.Confirm(CpBot.Suggest(view.MyHand)[0])));
        Assert.Equal(CpPhase.Showdown, room.GetView("stranger").Phase);
        Assert.NotNull(room.GetView("stranger").Result);
    }

    [Fact]
    public void NoTimerWaitsForThePlayer()
    {
        var (room, advance) = Quick(new CpRoomSettings { TurnSeconds = 0 });
        using var _ = room;
        advance(0);
        advance(3600);
        Assert.Equal(CpPhase.Arranging, room.GetView("me").Phase);
    }

    [Fact]
    public void AMatchLeftToTheTimerIsPlayedAndSavedOnce()
    {
        var (room, advance) = Quick(new CpRoomSettings { TurnSeconds = 60, Rounds = 2 });
        using var _ = room;
        var saved = new Saved();
        room.Archive = saved;
        for (int i = 0; i < 12 && !room.IsFinished; i++) { advance(0); advance(61); }
        Assert.True(room.IsFinished);
        advance(61);
        var game = Assert.Single(saved.Games);
        Assert.Equal((GameType.ChinesePoker, 2, 4), (game.Type, game.PlyCount, game.Players.Count));
        Assert.Equal(0, game.Players.Sum(p => p.Score));
        Assert.True(room.PlayAgain("me"));
        Assert.Equal(1, room.GetView("me").RoundNumber);
    }
}
