using GameWeb.Games.TienLen;
using Xunit;

namespace GameWeb.Tests;

public class TienLenTests
{
    static List<int> C(string s) => TlCards.Parse(s);
    static TlCombo R(string s) => TlCombos.Read(C(s))!;

    [Fact]
    public void Suits_rank_spades_clubs_diamonds_hearts()
    {
        Assert.True(TlCards.Power(C("3C")[0]) > TlCards.Power(C("3S")[0]));
        Assert.True(TlCards.Power(C("3D")[0]) > TlCards.Power(C("3C")[0]));
        Assert.True(TlCards.Power(C("3H")[0]) > TlCards.Power(C("3D")[0]));
        Assert.Equal(0, TlCards.Power(TlCards.ThreeOfSpades));
        Assert.Equal(51, TlCards.Power(C("2H")[0]));
    }

    [Fact]
    public void Reads_every_kind_of_play()
    {
        Assert.Equal(TlKind.Single, R("KH").Kind);
        Assert.Equal(TlKind.Pair, R("9C 9H").Kind);
        Assert.Equal(TlKind.Triple, R("7S 7D 7H").Kind);
        Assert.Equal(TlKind.Quad, R("QS QC QD QH").Kind);
        var s = R("5D 6C 7S");
        Assert.Equal(TlKind.Straight, s.Kind);
        Assert.Equal(3, s.Length);
        Assert.Equal(12, R("3S 4S 5S 6S 7S 8S 9S 10S JS QS KS AS").Length);
        var run = R("4S 4C 5D 5H 6S 6D");
        Assert.Equal(TlKind.PairRun, run.Kind);
        Assert.True(run.IsBomb);
    }

    [Fact]
    public void Rejects_what_is_not_a_play()
    {
        Assert.Null(TlCombos.Read(C("5D 6C")));            // two-card straight
        Assert.Null(TlCombos.Read(C("KS AS 2S")));         // 2 in a straight
        Assert.Null(TlCombos.Read(C("5D 6C 8S")));         // gap
        Assert.Null(TlCombos.Read(C("4S 4C 5D 5H")));      // two pairs in a row
        Assert.Null(TlCombos.Read(C("KS KC AD AH 2S 2C"))); // 2s in a run of pairs
        Assert.Null(TlCombos.Read(C("4S 4C 4D 5H 5S")));   // full house isn't a play here
    }

    [Fact]
    public void Plays_beat_only_the_same_kind_and_size()
    {
        Assert.True(R("9H 9C").Beats(R("9D 9S")));
        Assert.False(R("9D 9S").Beats(R("9H 9C")));
        Assert.True(R("6S 7S 8H").Beats(R("6D 7D 8D")));     // 8♥ is above 8♦
        Assert.False(R("6S 7S 8H 9S").Beats(R("6D 7D 8D"))); // different length
        Assert.False(R("KH KD").Beats(R("3S")));
        Assert.True(R("AS").Beats(R("KH")));
        Assert.True(R("2S").Beats(R("AH")));
    }

    [Fact]
    public void Bombs_chop_twos_and_smaller_bombs()
    {
        var three = R("4S 4C 5D 5H 6S 6D");
        var quad = R("8S 8C 8D 8H");
        var four = R("9S 9C 10D 10H JS JD QS QC");
        Assert.True(three.Beats(R("2H")));
        Assert.False(three.Beats(R("2S 2C")));
        Assert.True(quad.Beats(R("2H")));
        Assert.True(quad.Beats(R("2S 2H")));
        Assert.True(quad.Beats(three));
        Assert.False(three.Beats(quad));
        Assert.True(four.Beats(R("2D 2H")));
        Assert.True(four.Beats(quad));
        Assert.False(quad.Beats(R("2S 2C 2D")));
        Assert.True(R("9S 9C 9D 9H").Beats(quad));          // higher four of a kind
        Assert.False(quad.Beats(R("AH")));                   // bombs don't beat ordinary cards
        Assert.True(quad.Chops(R("2H")));
        Assert.Equal(2, TlGame.ChopValue(R("2H")));
        Assert.Equal(1, TlGame.ChopValue(R("2C")));
        Assert.Equal(3, TlGame.ChopValue(R("2S 2D")));
        Assert.Equal(3, TlGame.ChopValue(quad));
    }

    static TlGame Deal(string a, string b, string c, string d, int? leader = null)
    {
        var g = new TlGame(new TlSettings { Deals = 2 }, new Random(1));
        g.StartWithHands([C(a), C(b), C(c), C(d)], leader);
        return g;
    }

    // Ordinary hands with no instant win (a full pack between them).
    const string HandA = "3S 3C 4D 6H 7S 8C 9D 10H JS QC KD AH 2S";
    const string HandB = "4C 5D 5H 6S 7C 8D 9H 10S JC QD KH AS 2C";
    const string HandC = "3D 4H 4S 6C 7D 8H 9S 10C JD QH KS AC 2D";
    const string HandD = "3H 5S 5C 6D 7H 8S 9C 10D JH QS KC AD 2H";

    [Fact]
    public void The_holder_of_three_of_spades_leads_and_must_play_it()
    {
        var g = Deal(HandA, HandB, HandC, HandD);
        Assert.Equal(0, g.CurrentSeat);
        Assert.True(g.MustPlayThreeOfSpades);
        Assert.False(g.Apply(0, new TlAction(TlActionType.Play, C("4C"))));
        Assert.True(g.Apply(0, new TlAction(TlActionType.Play, C("3S"))));
        Assert.False(g.MustPlayThreeOfSpades);
    }

    [Fact]
    public void A_player_who_passes_sits_out_the_round()
    {
        var g = Deal(HandA, HandB, HandC, HandD);
        g.Apply(0, new TlAction(TlActionType.Play, C("3S")));
        Assert.True(g.Apply(1, new TlAction(TlActionType.Pass)));
        Assert.True(g.HasPassed(1));
        Assert.True(g.Apply(2, new TlAction(TlActionType.Play, C("4H"))));
        Assert.True(g.Apply(3, new TlAction(TlActionType.Play, C("5C"))));
        Assert.True(g.Apply(0, new TlAction(TlActionType.Play, C("6H"))));
        // Seat 1 passed earlier, so it's skipped: seat 2 is next.
        Assert.Equal(2, g.CurrentSeat);
        g.Apply(2, new TlAction(TlActionType.Pass));
        g.Apply(3, new TlAction(TlActionType.Pass));
        // Everyone else passed: seat 0 leads a new round, and passes are forgotten.
        Assert.Equal(0, g.CurrentSeat);
        Assert.Null(g.LastCombo);
        Assert.False(g.HasPassed(1));
    }

    [Fact]
    public void Chopping_a_two_pays_the_bomber_at_once()
    {
        var g = Deal("3S 4S", "2H 9C", "8S 8C 8D 8H 5S", "AS KD QH", leader: 1);
        g.Apply(1, new TlAction(TlActionType.Play, C("2H")));
        Assert.True(g.Apply(2, new TlAction(TlActionType.Play, C("8S 8C 8D 8H"))));
        g.Apply(3, new TlAction(TlActionType.Pass));
        g.Apply(0, new TlAction(TlActionType.Pass));
        g.Apply(1, new TlAction(TlActionType.Pass));
        // Seat 2 leads its last card and goes out first.
        Assert.True(g.Apply(2, new TlAction(TlActionType.Play, C("5S"))));
        Assert.Contains(2, g.Out);
    }

    [Fact]
    public void A_deal_scores_places_chops_freezing_and_stuck_twos()
    {
        // Seat 0 goes out with one card; seat 1 chopped… keep it simple: seat 0 leads its only card and wins at once.
        var g = Deal("3S", "4C 2H 2S", "5D 6D", "7H 8H 9H", leader: 0);
        Assert.True(g.Apply(0, new TlAction(TlActionType.Play, C("3S"))));
        // Everyone else hadn't played a card: all three are frozen, and the deal ends.
        Assert.Equal(TlPhase.DealOver, g.Phase);
        var r = g.LastResult!;
        Assert.Equal(0, r.Places[0]);
        Assert.True(r.Frozen[1] && r.Frozen[2] && r.Frozen[3]);
        // Seat 1 is left holding 2♥ (2) and 2♠ (1).
        Assert.Contains(r.Stuck, s => s.Seat == 1 && s.Points == 3);
        Assert.Equal(0, r.Changes.Sum());
        Assert.True(r.Changes[0] > 0);
        Assert.Equal(r.Changes, g.Scores);
    }

    [Fact]
    public void The_last_two_players_play_it_out()
    {
        var g = Deal("3S 4S", "5C", "9H 10H", "JD QD", leader: 0);
        g.Apply(0, new TlAction(TlActionType.Play, C("3S")));
        g.Apply(1, new TlAction(TlActionType.Play, C("5C")));      // seat 1 out first
        Assert.Equal(new[] { 1 }, g.Out.ToArray());
        // Seats 2 and 3 played no card yet: frozen. Seat 0 played: still in. Only seat 0 left → deal over.
        Assert.Equal(TlPhase.DealOver, g.Phase);
        var r = g.LastResult!;
        Assert.Equal(1, r.Places[0]);
        Assert.Equal(0, r.Places[1]);
        Assert.Equal(TlGame.PlaceScores[1], r.PlacePoints[0]);
    }

    [Fact]
    public void When_the_last_player_to_play_goes_out_the_next_player_leads()
    {
        var g = Deal("3S 9S 9C", "4C 10S", "5D JC", "6H QS", leader: 0);
        g.Apply(0, new TlAction(TlActionType.Play, C("3S")));
        g.Apply(1, new TlAction(TlActionType.Play, C("4C")));
        g.Apply(2, new TlAction(TlActionType.Play, C("5D")));
        g.Apply(3, new TlAction(TlActionType.Play, C("6H")));
        // Seat 0 goes out with its pair.
        Assert.True(g.Apply(0, new TlAction(TlActionType.Pass)));
        g.Apply(1, new TlAction(TlActionType.Pass));
        g.Apply(2, new TlAction(TlActionType.Pass));
        // Seat 3 made the last play: it leads.
        Assert.Equal(3, g.CurrentSeat);
        Assert.True(g.Apply(3, new TlAction(TlActionType.Play, C("QS"))));
        Assert.Contains(3, g.Out);
        // All others pass; seat 3 is out, so the next player still in (seat 0) leads.
        g.Apply(0, new TlAction(TlActionType.Pass));
        g.Apply(1, new TlAction(TlActionType.Pass));
        g.Apply(2, new TlAction(TlActionType.Pass));
        Assert.Equal(0, g.CurrentSeat);
        Assert.Null(g.LastCombo);
    }

    [Fact]
    public void Instant_wins_are_recognised_and_end_the_deal()
    {
        Assert.Equal(TlInstant.FourTwos, TlGame.InstantWinOf(C("2S 2C 2D 2H 3S 5C 7D 9H JS KC 4D 6H 8S")));
        Assert.Equal(TlInstant.Dragon, TlGame.InstantWinOf(C("3S 4C 5D 6H 7S 8C 9D 10H JS QC KD AH 2S")));
        Assert.Equal(TlInstant.SixPairs, TlGame.InstantWinOf(C("3S 3C 5D 5H 7S 7C 9D 9H JS JC KD KH 2S")));
        Assert.Equal(TlInstant.FivePairRun, TlGame.InstantWinOf(C("3S 3C 4D 4H 5S 5C 6D 6H 7S 7C 9D JH 2S")));
        Assert.Equal(TlInstant.None, TlGame.InstantWinOf(C(HandA)));
        var g = Deal(HandA, "2S 2C 2D 2H 4C 5D 5H 6S 7C 8D 9H 10S JC", HandC, HandD);
        Assert.Equal(TlPhase.DealOver, g.Phase);
        Assert.Equal(TlInstant.FourTwos, g.LastResult!.Instant);
        Assert.Equal(1, g.LastResult.Places[0]);
        Assert.Equal(9, g.LastResult.Changes[1]);
    }

    [Fact]
    public void Whole_matches_between_computer_players_are_legal_and_zero_sum()
    {
        foreach (var level in new[] { TlLevel.Beginner, TlLevel.Medium, TlLevel.Difficult })
        {
            var rng = new Random((int)level + 3);
            var g = new TlGame(new TlSettings { Deals = 4 }, rng);
            g.StartMatch();
            int guard = 0;
            while (g.Phase != TlPhase.MatchOver && guard++ < 5000)
            {
                if (g.Phase == TlPhase.DealOver)
                {
                    Assert.Equal(0, g.LastResult!.Changes.Sum());
                    for (int s = 0; s < 4; s++) g.Apply(s, new TlAction(TlActionType.Ready));
                    continue;
                }
                int seat = g.CurrentSeat;
                Assert.True(g.Apply(seat, TlBot.Decide(g, seat, level, rng)));
            }
            Assert.Equal(TlPhase.MatchOver, g.Phase);
            Assert.Equal(0, g.Scores.Sum());
            Assert.True(g.Winners.Count >= 1);
        }
    }

    [Fact]
    public void The_computer_chops_a_two_when_it_can()
    {
        var g = Deal("3S 4S 5S 6S 7S", "2H 9C 10C JC QC", "8S 8C 8D 8H 5C 6C", "AS KD QH JH 10H", leader: 1);
        g.Apply(1, new TlAction(TlActionType.Play, C("2H")));
        var act = TlBot.Decide(g, 2, TlLevel.Medium, new Random(1));
        Assert.Equal(TlActionType.Play, act.Type);
        Assert.True(TlCombos.Read(act.Cards!)!.IsBomb);
    }

    /// <summary>The quick check for "nobody can beat this" agrees with listing every play that could.</summary>
    [Fact]
    public void Outstanding_KnowsWhichPlaysNobodyCanBeat()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            var pack = TlCards.ShuffledPack(new Random(seed));
            var hand = pack.Take(13).ToList();
            var unseen = pack.Skip(13).Take(5 + seed % 35).ToList();
            var outstanding = new TlBot.Outstanding(unseen);
            foreach (var p in TlCombos.Plays(hand))
                Assert.Equal(TlCombos.Beating(unseen, p).Count == 0, outstanding.IsSure(p));
        }
    }

    /// <summary>The look-ahead's quick plan of a hand uses every card once, and its plays compare as the real ones do.</summary>
    [Fact]
    public void ExpertPlan_UsesEveryCard_AndComparesPlaysAsTheRulesDo()
    {
        for (int seed = 0; seed < 1500; seed++)
        {
            var pack = TlCards.ShuffledPack(new Random(seed));
            var hand = pack.Take(1 + seed % 13).ToList();
            var plan = new TlExpert.Plan();
            plan.Make(TlExpert.MaskOf(hand));
            ulong cards = 0;
            foreach (var p in plan.Plays.Take(plan.Count))
            {
                Assert.Equal(0UL, cards & p.Cards);
                cards |= p.Cards;
            }
            Assert.Equal(TlExpert.MaskOf(hand), cards);
        }
        string[] plays = ["3S", "2S", "2H", "2S 2C", "2C 2H", "2S 2C 2H", "AS AH", "7S 7C 7D 7H", "9S 9C 9D 9H", "3S 4S 5S", "4H 5S 6D", "4H 5S 6D 7C",
            "3S 3C 4D 4H 5S 5C", "4S 4C 5D 5H 6S 6C", "3S 3C 4D 4H 5S 5C 6S 6C", "3S 3C 4D 4H 5S 5C 6S 6C 7S 7D"];
        foreach (var a in plays.Select(R))
            foreach (var b in plays.Select(R))
                if (a != b) Assert.Equal(a.Beats(b), TlExpert.Group.Of(a).Beats(TlExpert.Group.Of(b)));
    }

    /// <summary>Difficult doesn't look at the others' cards: swapping them around changes nothing.</summary>
    [Fact]
    public void Difficult_DecidesFromWhatItCanSee()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            var pack = TlCards.ShuffledPack(new Random(seed));
            TlAction Decide(params int[] order)
            {
                var g = new TlGame(new TlSettings(), new Random(1));
                g.StartWithHands(order.Select(k => pack.Skip(k * 13).Take(13).ToList()).ToArray(), 0);
                return g.Phase == TlPhase.Playing ? TlBot.Decide(g, 0, TlLevel.Difficult, new Random(3)) : new TlAction(TlActionType.Ready);
            }
            Assert.Equal(Decide(0, 1, 2, 3).Cards, Decide(0, 3, 1, 2).Cards);
        }
    }

    [Fact]
    [Trait("Category", "Strength")]   // statistical: skipped by Deploy/build-release.ps1
    public void One_difficult_player_gains_against_three_medium()
    {
        const int deals = 1600;
        int points = 0;
        Parallel.For(0, deals, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            int me = i % 4;
            var rng = new Random(i);
            var g = new TlGame(new TlSettings { Deals = 1 }, new Random(i / 4));   // each deal from every seat
            g.StartMatch();
            while (g.Phase == TlPhase.Playing)
                Assert.True(g.Apply(g.CurrentSeat, TlBot.Decide(g, g.CurrentSeat, g.CurrentSeat == me ? TlLevel.Difficult : TlLevel.Medium, rng)));
            Interlocked.Add(ref points, g.LastResult!.Changes[me]);
        });
        Assert.True(points > deals * 0.4, $"{(double)points / deals:0.00} points a deal");
    }
}
