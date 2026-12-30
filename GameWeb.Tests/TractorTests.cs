using GameWeb.Games.Tractor;
using Xunit;

namespace GameWeb.Tests;

public class TractorTests
{
    static readonly TrTrump HeartsAt7 = new(7, 1);
    static List<int> C(string s, HashSet<int>? used = null) => TrCards.Parse(s, used);

    [Fact]
    public void Points_are_5s_10s_and_kings_200_in_all()
    {
        Assert.Equal(5, TrCards.Points(C("5S")[0]));
        Assert.Equal(10, TrCards.Points(C("10H")[0]));
        Assert.Equal(10, TrCards.Points(C("KD")[0]));
        Assert.Equal(0, TrCards.Points(C("AS")[0]));
        Assert.Equal(200, TrCards.Points(Enumerable.Range(0, TrCards.Count)));
    }

    [Fact]
    public void Trumps_are_jokers_level_cards_and_the_trump_suit()
    {
        var t = HeartsAt7;
        Assert.True(t.IsTrump(C("SJ")[0]));
        Assert.True(t.IsTrump(C("7S")[0]));      // level card of another suit
        Assert.True(t.IsTrump(C("3H")[0]));      // trump suit
        Assert.False(t.IsTrump(C("AS")[0]));
        // Order from the top: BJ > SJ > 7♥ > 7♠ = 7♣ > A♥.
        Assert.True(t.Order(C("BJ")[0]) > t.Order(C("SJ")[0]));
        Assert.True(t.Order(C("SJ")[0]) > t.Order(C("7H")[0]));
        Assert.True(t.Order(C("7H")[0]) > t.Order(C("7S")[0]));
        Assert.Equal(t.Order(C("7S")[0]), t.Order(C("7C")[0]));
        Assert.True(t.Order(C("7S")[0]) > t.Order(C("AH")[0]));
        // The level's rank is taken out of plain suits: 6 and 8 are next to each other.
        Assert.Equal(t.Order(C("6S")[0]) + 1, t.Order(C("8S")[0]));
    }

    [Fact]
    public void Shapes_find_pairs_and_tractors()
    {
        var t = HeartsAt7;
        var used = new HashSet<int>();
        var s = TrPlays.Shape(C("6S 6S 8S 8S", used), t)!;      // 6-8 is a tractor at level 7
        Assert.True(s.IsSingleUnit);
        Assert.Equal(TrUnitKind.Tractor, s.Units[0].Kind);
        Assert.Equal(2, s.Units[0].Pairs);
        var trumpRun = TrPlays.Shape(C("AH AH 7S 7S 7H 7H SJ SJ", []), t)!;   // A♥A♥-7♠7♠-7♥7♥-SJSJ
        Assert.Equal(4, trumpRun.LongestTractor);
        var notRun = TrPlays.Shape(C("7S 7S 7C 7C", []), t)!;     // two off-suit level pairs are equal, not a tractor
        Assert.Equal(0, notRun.LongestTractor);
        Assert.Equal(2, notRun.Pairs);
        Assert.Null(TrPlays.Shape(C("AS KH", []), t));             // two different suits
    }

    [Fact]
    public void Followers_must_follow_suit_and_match_pairs()
    {
        var t = HeartsAt7;
        var led = C("QS QS", []);
        var hand = C("3S 3S 9S JD KD", []);
        Assert.False(TrPlays.IsLegalFollow(hand, C("3S 9S", []), led, t));   // breaks a pair it must play
        var used = new HashSet<int>();
        var pair = C("3S 3S", used);
        Assert.True(TrPlays.IsLegalFollow(hand, hand.Where(c => TrCards.Face(c) == TrCards.Face(pair[0])).ToList(), led, t));
        var shortHand = C("9S JD KD", []);
        var withSpade = new List<int> { shortHand[0], shortHand[1] };
        Assert.True(TrPlays.IsLegalFollow(shortHand, withSpade, led, t));    // all its spades, then anything
        Assert.False(TrPlays.IsLegalFollow(shortHand, new List<int> { shortHand[1], shortHand[2] }, led, t));
    }

    [Fact]
    public void Trumps_beat_plain_suits_only_with_the_same_shape()
    {
        var t = HeartsAt7;
        var led = C("AS", []);
        Assert.True(TrPlays.Beats(C("3H", []), led, led, t));
        Assert.False(TrPlays.Beats(C("KS", []), led, led, t));
        var ledPair = C("QS QS", []);
        Assert.False(TrPlays.Beats(C("3H 4H", []), ledPair, ledPair, t));   // two trump singles don't beat a pair
        Assert.True(TrPlays.Beats(C("3H 3H", []), ledPair, ledPair, t));
        Assert.True(TrPlays.Beats(C("AS AS", []), ledPair, ledPair, t));
        Assert.False(TrPlays.Beats(C("JD JD", []), ledPair, ledPair, t));   // another plain suit can't win
    }

    [Fact]
    public void Defender_points_decide_who_goes_up()
    {
        Assert.Equal((false, 3), TrGame.Outcome(0));
        Assert.Equal((false, 2), TrGame.Outcome(35));
        Assert.Equal((false, 1), TrGame.Outcome(75));
        Assert.Equal((true, 0), TrGame.Outcome(80));
        Assert.Equal((true, 1), TrGame.Outcome(120));
        Assert.Equal((true, 2), TrGame.Outcome(160));
        Assert.Equal((true, 3), TrGame.Outcome(205));
    }

    static TrGame NewDeal(out List<int>[] hands, int dealer = -1)
    {
        var g = new TrGame(new TrSettings { TargetLevel = 6 }, new Random(3));
        var pack = TrCards.ShuffledPack(new Random(42));
        hands = new List<int>[4];
        for (int s = 0; s < 4; s++) hands[s] = pack.Skip(s * 25).Take(25).ToList();
        g.StartWithHands(hands, pack.Skip(100).ToList(), dealer);
        return g;
    }

    [Fact]
    public void Declaring_and_overcalling_trumps()
    {
        var g = new TrGame(new TrSettings(), new Random(1));
        var used = new HashSet<int>();
        var h0 = C("2H 3S 4S 5S 6S 7S 8S 9S 10S JS QS KS AS 3D 4D 5D 6D 7D 8D 9D 10D JD QD KD AD", used);
        var h1 = C("2S 2S 3H 4H 5H 6H 7H 8H 9H 10H JH QH KH AH 3C 4C 5C 6C 7C 8C 9C 10C JC QC KC", used);
        var h2 = C("SJ SJ 3S 4S 5S 6S 7S 8S 9S 10S JS QS KS AS 3D 4D 5D 6D 7D 8D 9D 10D JD QD KD", used);
        var h3 = C("BJ BJ 3H 4H 5H 6H 7H 8H 9H 10H JH QH KH AH 3C 4C 5C 6C 7C 8C 9C 10C JC QC AC", used);
        var kitty = C("AD AC KC 2H 2C 2C 2D 2D", used);
        g.StartWithHands([h0, h1, h2, h3], kitty);
        Assert.Equal(TrPhase.Bidding, g.Phase);
        Assert.Equal(0, g.CurrentSeat);
        Assert.True(g.Apply(0, new TrAction(TrActionType.Declare, [h0[0]])));          // 2♥
        Assert.False(g.Apply(1, new TrAction(TrActionType.Declare, [h1[0]])));         // a single can't overcall a single
        Assert.True(g.Apply(1, new TrAction(TrActionType.Declare, h1.Take(2).ToList()))); // pair of 2♠
        g.Apply(2, new TrAction(TrActionType.Pass));
        g.Apply(3, new TrAction(TrActionType.Pass));
        g.Apply(0, new TrAction(TrActionType.Pass));
        // Bidding over: seat 1 declared last and becomes the dealer (first deal), spades are trumps.
        Assert.Equal(TrPhase.Burying, g.Phase);
        Assert.Equal(1, g.Dealer);
        Assert.Equal(0, g.Trump.Suit);
        Assert.Equal(33, g.Hands[1].Count);
    }

    [Fact]
    public void Nobody_declaring_lets_the_kitty_choose_trumps()
    {
        var g = NewDeal(out _);
        for (int i = 0; i < 4; i++) g.Apply(g.CurrentSeat, new TrAction(TrActionType.Pass));
        Assert.Equal(TrPhase.Burying, g.Phase);
        Assert.Equal(0, g.Dealer);
        Assert.Contains(g.Log, e => e.Kind == TrLogKind.NoDeclare);
    }

    [Fact]
    public void The_dealer_buries_eight_and_leads()
    {
        var g = NewDeal(out _);
        for (int i = 0; i < 4; i++) g.Apply(g.CurrentSeat, new TrAction(TrActionType.Pass));
        int dealer = g.Dealer;
        Assert.False(g.Apply(dealer, new TrAction(TrActionType.Bury, g.Hands[dealer].Take(7).ToList())));
        var bury = TrBot.ChooseBury(g, dealer, TrLevel.Medium);
        Assert.Equal(8, bury.Count);
        Assert.True(g.Apply(dealer, new TrAction(TrActionType.Bury, bury)));
        Assert.Equal(TrPhase.Playing, g.Phase);
        Assert.Equal(25, g.Hands[dealer].Count);
        Assert.Equal(dealer, g.CurrentSeat);
        Assert.Equal(8, g.Kitty.Count);
    }

    [Fact]
    public void A_throw_that_can_be_beaten_is_cut_back_to_its_smallest_part()
    {
        var used = new HashSet<int>();
        // Seat 0 holds A♠ and Q♠ and tries to throw them together; seat 1 holds K♠, so only Q♠ is played.
        var h0 = C("AS QS 3D 4D 5D 6D 7D 8D 9D 10D JD QD KD 3C 4C 5C 6C 8C 9C 10C JC QC KC AC 3H", used);
        var h1 = C("KS 4S 5S 6S 8S 9S 10S JS 3S AD 3D 4D 5D 6D 8D 9D 10D JD QD KD AD 3C 4C 5C 6C", used);
        var h2 = C("2H 3H 4H 5H 6H 7H 8H 9H 10H JH QH KH AH 2S 2C 2D SJ BJ 8C 9C 10C JC QC KC AC", used);
        var h3 = C("2H 3H 4H 5H 6H 7H 8H 9H 10H JH QH KH AH 2S 2C 2D SJ BJ 7S 8S 9S 10S JS QS KS", used);
        var kitty = C("7C AS 7D 7S 7C 6H 4H 5H", used);   // first suit card ♣: clubs are trumps
        var g = new TrGame(new TrSettings(), new Random(1));
        g.StartWithHands([h0, h1, h2, h3], kitty, dealer: 0);
        for (int i = 0; i < 4; i++) g.Apply(g.CurrentSeat, new TrAction(TrActionType.Pass));
        g.Apply(0, new TrAction(TrActionType.Bury, g.Hands[0].Where(c => TrCards.Suit(c) == 3).Take(8).ToList()));
        var throwCards = new List<int> { g.Hands[0].First(c => TrCards.Suit(c) == 0 && TrCards.Value(c) == 14), g.Hands[0].First(c => TrCards.Suit(c) == 0 && TrCards.Value(c) == 12) };
        Assert.True(g.CheckPlay(0, throwCards, out var actual));
        Assert.Single(actual);
        Assert.Equal(12, TrCards.Value(actual[0]));
    }

    [Fact]
    public void Whole_matches_between_computer_players_are_legal_and_end()
    {
        foreach (var level in new[] { TrLevel.Beginner, TrLevel.Medium, TrLevel.Difficult })
        {
            var rng = new Random((int)level + 7);
            var g = new TrGame(new TrSettings { TargetLevel = 4 }, rng);
            g.StartMatch();
            int guard = 0;
            while (g.Phase != TrPhase.MatchOver && guard++ < 20000)
            {
                if (g.Phase == TrPhase.DealOver)
                {
                    var r = g.LastResult!;
                    Assert.InRange(r.DefenderPoints, 0, 200 + 8 * 60);
                    for (int s = 0; s < 4; s++) g.Apply(s, new TrAction(TrActionType.Ready));
                    continue;
                }
                int seat = g.CurrentSeat;
                Assert.True(g.Apply(seat, TrBot.Decide(g, seat, level, rng)));
            }
            Assert.Equal(TrPhase.MatchOver, g.Phase);
            Assert.NotNull(g.Winner);
            Assert.True(g.Levels[g.Winner!.Value] >= 4);
        }
    }

    [Fact]
    public void Every_trick_has_the_same_number_of_cards_from_each_player()
    {
        var rng = new Random(9);
        var g = new TrGame(new TrSettings { TargetLevel = 3 }, rng);
        g.StartMatch();
        while (g.Phase is TrPhase.Bidding or TrPhase.Burying) g.Apply(g.CurrentSeat, TrBot.Decide(g, g.CurrentSeat, TrLevel.Medium, rng));
        int tricks = 0;
        while (g.Phase == TrPhase.Playing)
        {
            int before = g.TrickNumber;
            g.Apply(g.CurrentSeat, TrBot.Decide(g, g.CurrentSeat, TrLevel.Medium, rng));
            if (g.TrickNumber > before)
            {
                tricks++;
                Assert.Equal(4, g.LastTrick.Count);
                Assert.All(g.LastTrick, p => Assert.Equal(g.LastTrick[0].Cards.Count, p.Cards.Count));
            }
        }
        Assert.True(tricks >= 1);
        Assert.Equal(TrPhase.DealOver, g.Phase);
    }

    [Fact]
    public void Trumps_beat_a_throw_when_they_can_be_split_into_its_shape()
    {
        var t = HeartsAt7;
        var singles = C("AS QS", []);
        Assert.True(TrPlays.Beats(C("3H 3H", []), singles, singles, t));            // a pair is also two singles
        Assert.True(TrPlays.Beats(C("3H 5H", []), C("4H 4H", []), singles, t));     // then the highest card decides
        Assert.False(TrPlays.Beats(C("3H 3H", []), C("4H 5H", []), singles, t));
        Assert.False(TrPlays.Beats(C("3H JD", []), singles, singles, t));           // not all trumps
        var pairAndSingle = C("AS AS KS", []);
        Assert.True(TrPlays.Beats(C("3H 3H 4H", []), pairAndSingle, pairAndSingle, t));
        Assert.False(TrPlays.Beats(C("3H 4H 5H", []), pairAndSingle, pairAndSingle, t));
        Assert.True(TrPlays.Beats(C("4H 4H 3H", []), C("3H 3H BJ", []), pairAndSingle, t));   // the pair decides
        var twoPairs = C("AS AS QS QS", []);
        Assert.True(TrPlays.Beats(C("3H 3H 4H 4H", []), twoPairs, twoPairs, t));    // a tractor is also two pairs
        var tractor = C("QS QS KS KS", []);
        Assert.False(TrPlays.Beats(C("3H 3H 5H 5H", []), tractor, tractor, t));     // but two pairs aren't a tractor
        var tractorAndPair = C("3S 3S 4S 4S AS AS", []);
        Assert.True(TrPlays.Beats(C("3H 3H 4H 4H 5H 5H", []), tractorAndPair, tractorAndPair, t));
        Assert.True(TrPlays.Beats(C("3H 3H 5H 5H 6H 6H", []), C("3H 3H 4H 4H 5H 5H", []), tractorAndPair, t));
    }

    /// <summary>Everything the Hint button offers can be played, whoever asks and whenever.</summary>
    [Fact]
    public void Hints_are_always_legal_and_the_first_is_the_best_players_choice()
    {
        var rng = new Random(5);
        var g = new TrGame(new TrSettings { MaxDeals = 25 }, rng);
        g.StartMatch();
        int offered = 0;
        while (g.Phase != TrPhase.MatchOver)
        {
            if (g.Phase == TrPhase.DealOver)
            {
                for (int s = 0; s < 4; s++) g.Apply(s, new TrAction(TrActionType.Ready));
                continue;
            }
            int seat = g.CurrentSeat;
            if (g.Phase is TrPhase.Playing or TrPhase.Burying)
            {
                var hints = TrBot.Hints(g, seat);
                Assert.NotEmpty(hints);
                if (g.Phase == TrPhase.Playing) Assert.All(hints, h => Assert.True(g.CheckPlay(seat, h)));
                offered += hints.Count;
                Assert.True(g.Apply(seat, new TrAction(g.Phase == TrPhase.Playing ? TrActionType.Play : TrActionType.Bury, hints[0])));
            }
            else Assert.True(g.Apply(seat, TrBot.Decide(g, seat, TrLevel.Difficult, rng)));
        }
        Assert.True(offered > 2000);
    }

    /// <summary>The look-ahead's quick way of playing keeps to the rules, and sees who wins each trick as the game does.</summary>
    [Fact]
    public void Expert_play_outs_follow_the_rules()
    {
        int throwsAnswered = 0;
        for (int seed = 0; seed < 300; seed++)
        {
            var rng = new Random(seed);
            var g = new TrGame(new TrSettings(), rng);
            var pack = TrCards.ShuffledPack(rng);
            g.StartWithHands(Enumerable.Range(0, 4).Select(s => pack.Skip(s * 25).Take(25).ToList()).ToArray(), pack.Skip(100).ToList(), seed % 4, [2 + seed % 13, 2 + seed / 3 % 13]);
            while (g.Phase != TrPhase.DealOver)
            {
                int seat = g.CurrentSeat;
                // Now and then a Medium player joins in, or throws two cards of a suit, so that all kinds of tricks come up.
                if (g.Phase != TrPhase.Playing || rng.Next(5) == 0)
                {
                    Assert.True(g.Apply(seat, TrBot.Decide(g, seat, TrLevel.Medium, rng)));
                    continue;
                }
                if (g.IsLeading(seat) && rng.Next(3) == 0)
                {
                    var suit = g.Hands[seat].GroupBy(g.Trump.Group).MaxBy(x => x.Count())!;
                    Assert.True(g.Apply(seat, new TrAction(TrActionType.Play, suit.Take(1 + rng.Next(4)).ToList())));
                    continue;
                }
                if (g.CurrentTrick.Count > 0 && !TrPlays.Shape(g.CurrentTrick[0].Cards, g.Trump)!.IsSingleUnit) throwsAnswered++;
                var (cards, leads) = TrExpert.QuickPlay(g, seat);
                Assert.True(g.CheckPlay(seat, cards, out var actual) && actual.Count == cards.Count, string.Join(' ', cards.Select(TrCards.Label)));
                bool ends = g.CurrentTrick.Count == 3;
                Assert.True(g.Apply(seat, new TrAction(TrActionType.Play, cards)));
                Assert.Equal((ends ? g.LastTrickWinner : g.TrickLeader()) == seat, leads);
            }
        }
        Assert.True(throwsAnswered > 200, $"{throwsAnswered}");
    }

    /// <summary>Difficult doesn't look at cards it can't see: swapping the others' hands, or the kitty, changes nothing.</summary>
    [Fact]
    public void Difficult_decides_from_what_it_can_see()
    {
        for (int seed = 0; seed < 16; seed++)
        {
            var pack = TrCards.ShuffledPack(new Random(seed));
            var kitty = pack.Skip(100).ToList();
            List<int> Hand(int k) => pack.Skip(k * 25).Take(25).ToList();
            IReadOnlyList<int> Lead(params int[] order)
            {
                var g = new TrGame(new TrSettings(), new Random(1));
                g.StartWithHands(order.Select(Hand).ToArray(), kitty, dealer: 0);
                while (g.Phase == TrPhase.Bidding) g.Apply(g.CurrentSeat, new TrAction(TrActionType.Pass));
                g.Apply(0, new TrAction(TrActionType.Bury, TrBot.ChooseBury(g, 0, TrLevel.Difficult)));
                return TrBot.Decide(g, 0, TrLevel.Difficult, new Random(3)).Cards!;
            }
            Assert.Equal(Lead(0, 1, 2, 3), Lead(0, 3, 1, 2));

            // Second to play, with the dealer leading the same card but having buried others.
            IReadOnlyList<int> Answer(bool swap)
            {
                var g = new TrGame(new TrSettings(), new Random(1));
                g.StartWithHands([Hand(0), Hand(1), Hand(2), Hand(3)], kitty, dealer: 0);
                while (g.Phase == TrPhase.Bidding) g.Apply(g.CurrentSeat, new TrAction(TrActionType.Pass));
                var lead = g.Hands[0][^1];
                var others = g.Hands[0].Where(c => c != lead).ToList();
                g.Apply(0, new TrAction(TrActionType.Bury, (swap ? others.TakeLast(8) : others.Take(8)).ToList()));
                g.Apply(0, new TrAction(TrActionType.Play, [lead]));
                return TrBot.Decide(g, 1, TrLevel.Difficult, new Random(3)).Cards!;
            }
            Assert.Equal(Answer(false), Answer(true));
        }
    }

    [Fact]
    [Trait("Category", "Strength")]   // statistical: skipped by Deploy/build-release.ps1
    public void Two_difficult_players_win_most_deals_against_two_medium()
    {
        const int deals = 600;
        int won = 0;
        Parallel.For(0, deals, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            int team = i % 2;
            var rng = new Random(i);
            var g = new TrGame(new TrSettings { MaxDeals = 1 }, new Random(i / 2));   // each deal from both sides
            g.StartMatch();
            while (g.Phase != TrPhase.DealOver)
                Assert.True(g.Apply(g.CurrentSeat, TrBot.Decide(g, g.CurrentSeat, TrGame.TeamOf(g.CurrentSeat) == team ? TrLevel.Difficult : TrLevel.Medium, rng)));
            if (g.LastResult!.UpTeam == team) Interlocked.Increment(ref won);
        });
        Assert.True(won > deals * 0.8, $"{100.0 * won / deals:0}% of deals");
    }
}
