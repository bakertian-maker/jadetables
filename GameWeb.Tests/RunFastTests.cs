using GameWeb.Games.RunFast;
using Xunit;

namespace GameWeb.Tests;

public class RunFastTests
{
    static List<int> C(string s) => RfCards.Parse(s);
    static RfCombo? R(string s, bool last = false) => RfCombos.Read(C(s), last);

    [Fact]
    public void The_pack_has_48_cards_with_one_two_and_no_ace_of_spades()
    {
        Assert.Equal(48, RfCards.Pack.Count);
        Assert.Contains(C("2S")[0], RfCards.Pack);
        Assert.DoesNotContain(C("2H")[0], RfCards.Pack);
        Assert.DoesNotContain(C("AS")[0], RfCards.Pack);
        Assert.Contains(C("AH")[0], RfCards.Pack);
    }

    [Fact]
    public void Reads_every_kind_of_play()
    {
        Assert.Equal(RfKind.Single, R("KH")!.Kind);
        Assert.Equal(RfKind.Pair, R("9C 9H")!.Kind);
        Assert.Equal(RfKind.PairRun, R("4S 4C 5D 5H")!.Kind);
        Assert.Equal(RfKind.Straight, R("5D 6C 7S 8H 9D")!.Kind);
        Assert.Equal(RfKind.TripleWithTwo, R("7S 7D 7H 3C 10D")!.Kind);
        Assert.Equal(7 - 3, R("7S 7D 7H 3C 10D")!.Key);
        var plane = R("8S 8D 8H 9S 9C 9D 3D 4H 6S JC")!;
        Assert.Equal(RfKind.Plane, plane.Kind);
        Assert.Equal(2, plane.Length);
        Assert.Equal(RfKind.Bomb, R("QS QC QD QH")!.Kind);
    }

    [Fact]
    public void Some_plays_only_as_last_cards()
    {
        Assert.Null(R("7S 7D 7H"));                 // three alone
        Assert.Null(R("7S 7D 7H 3C"));              // three with one
        Assert.NotNull(R("7S 7D 7H", last: true));
        Assert.NotNull(R("7S 7D 7H 3C", last: true));
        Assert.Null(R("5D 6C 7S 8H"));              // four-card straight
        Assert.Null(R("JS QS KS AH 2S"));           // 2 in a straight
        Assert.Null(R("7S 7D 7H 7C 3S"));           // four of a kind with a card isn't a play
    }

    [Fact]
    public void Beating_needs_the_same_kind_and_length_or_a_bomb()
    {
        Assert.True(R("6S 7S 8H 9S 10D")!.Beats(R("5D 6C 7S 8H 9D")!));
        Assert.False(R("6S 7S 8H 9S 10D JD")!.Beats(R("5D 6C 7S 8H 9D")!));
        Assert.True(R("2S")!.Beats(R("AH")!));
        Assert.True(R("4S 4C 4D 4H")!.Beats(R("2S")!));
        Assert.True(R("5S 5C 5D 5H")!.Beats(R("4S 4C 4D 4H")!));
        Assert.False(R("KS KC")!.Beats(R("4S 4C 4D 4H")!));
        // Going out with three and one card counts as three-with-two.
        Assert.True(R("9S 9D 9H 3C", last: true)!.Beats(R("7S 7D 7H 3D 10D")!));
    }

    static RfGame Deal(string a, string b, string c, int? leader = null)
    {
        var g = new RfGame(new RfSettings { Deals = 2 }, new Random(1));
        g.StartWithHands([C(a), C(b), C(c)], leader);
        return g;
    }

    [Fact]
    public void The_holder_of_three_of_spades_leads_and_must_play_it()
    {
        var g = Deal("3S 5C 9D", "4C 6D KH", "3D 7H QS");
        Assert.Equal(0, g.CurrentSeat);
        Assert.False(g.Apply(0, new RfAction(RfActionType.Play, C("5C"))));
        Assert.True(g.Apply(0, new RfAction(RfActionType.Play, C("3S"))));
    }

    [Fact]
    public void You_must_beat_if_you_can()
    {
        var g = Deal("3S 5C 9D", "4C 6D KH", "3D 7H QS");
        g.Apply(0, new RfAction(RfActionType.Play, C("3S")));
        Assert.True(g.CanBeat(1));
        Assert.False(g.Apply(1, new RfAction(RfActionType.Pass)));     // has 4♣, 6♦, K♥
        Assert.True(g.Apply(1, new RfAction(RfActionType.Play, C("KH"))));
        // Seat 2's highest is Q: it can't beat K, so it may pass.
        Assert.False(g.CanBeat(2));
        Assert.True(g.Apply(2, new RfAction(RfActionType.Pass)));
    }

    [Fact]
    public void A_single_must_be_your_highest_when_the_next_player_has_one_card()
    {
        var g = Deal("3S 5C 9D KD", "4C", "6D 7H QS JD", leader: 0);
        // Seat 1 (next) has one card: seat 0 leading a single must play K♦.
        Assert.Null(g.CheckPlay(0, C("3S")));
        Assert.NotNull(g.CheckPlay(0, C("KD")));
    }

    [Fact]
    public void A_winning_bomb_collects_from_each_player()
    {
        var g = Deal("4S 4C 4D 4H 9S 9C", "2S 5D", "6D 7H", leader: 1);
        g.Apply(1, new RfAction(RfActionType.Play, C("2S")));
        Assert.True(g.Apply(2, new RfAction(RfActionType.Pass)));
        Assert.True(g.Apply(0, new RfAction(RfActionType.Play, C("4S 4C 4D 4H"))));
        g.Apply(1, new RfAction(RfActionType.Pass));
        g.Apply(2, new RfAction(RfActionType.Pass));
        Assert.Contains(g.Log, e => e.Kind == RfLogKind.Bomb && e.Seat == 0);
        // Seat 0 leads its pair and goes out.
        Assert.True(g.Apply(0, new RfAction(RfActionType.Play, C("9S 9C"))));
        Assert.Equal(RfPhase.DealOver, g.Phase);
        var r = g.LastResult!;
        Assert.Equal(20, r.BombPoints[0]);
        Assert.Equal(-10, r.BombPoints[1]);
        Assert.Equal(0, r.Changes.Sum());
    }

    [Fact]
    public void Losers_pay_per_card_and_double_for_spring()
    {
        Assert.Equal(0, RfGame.CardPenalty(1, false));
        Assert.Equal(5, RfGame.CardPenalty(5, false));
        Assert.Equal(32, RfGame.CardPenalty(16, true));
        var g = Deal("3S", "4C 5D 6H", "7C 8D", leader: 0);
        g.Apply(0, new RfAction(RfActionType.Play, C("3S")));
        var r = g.LastResult!;
        Assert.True(r.Spring[1] && r.Spring[2]);
        Assert.Equal(-6, r.CardPoints[1]);
        Assert.Equal(-4, r.CardPoints[2]);
        Assert.Equal(10, r.CardPoints[0]);
    }

    [Fact]
    public void Whole_matches_between_computer_players_are_legal_and_zero_sum()
    {
        foreach (var level in new[] { RfLevel.Beginner, RfLevel.Medium, RfLevel.Difficult })
        {
            var rng = new Random((int)level + 11);
            var g = new RfGame(new RfSettings { Deals = 4 }, rng);
            g.StartMatch();
            int guard = 0;
            while (g.Phase != RfPhase.MatchOver && guard++ < 5000)
            {
                if (g.Phase == RfPhase.DealOver)
                {
                    Assert.Equal(0, g.LastResult!.Changes.Sum());
                    for (int s = 0; s < 3; s++) g.Apply(s, new RfAction(RfActionType.Ready));
                    continue;
                }
                int seat = g.CurrentSeat;
                Assert.True(g.Apply(seat, RfBot.Decide(g, seat, level, rng)));
            }
            Assert.Equal(RfPhase.MatchOver, g.Phase);
            Assert.Equal(0, g.Scores.Sum());
        }
    }

    [Fact]
    public void Planes_that_can_be_read_in_two_ways_count_as_the_best_that_works()
    {
        // 3-4 with three 5s and a 6 to carry, or 4-5 with three 3s and a 6: the higher one counts.
        var cards = C("3S 3H 3C 4S 4H 4C 5S 5H 5C 6S");
        var plane = RfCombos.Read(cards)!;
        Assert.Equal((RfKind.Plane, 5 - 3, 2), (plane.Kind, plane.Key, plane.Length));
        // As the last cards they are a plane of three, unless only the shorter one beats what is on the table.
        Assert.Equal(3, RfCombos.Read(cards, lastCards: true)!.Length);
        var last = R("3D 3H 3C 4D 4H 4C 7S 7H 8S 8H")!;
        Assert.Equal((5 - 3, 2), (RfCombos.Read(cards, lastCards: true, last)!.Key, RfCombos.Read(cards, lastCards: true, last)!.Length));
        Assert.Contains(RfCombos.Beating(cards, last), p => p.Cards.Count == cards.Count);
        Assert.Null(RfCombos.Read(cards, lastCards: true, R("5D 5H 5C 6D 6H 6C 7S 7H 8S 8H")));
    }

    [Fact]
    public void Three_with_two_can_come_out_of_four_of_a_kind()
    {
        var plays = RfCombos.Plays(C("9S 9H 9C 9D 3S 4H 5C"));
        Assert.Contains(plays, p => p.Kind == RfKind.TripleWithTwo && p.Key == 9 - 3);
        Assert.Contains(plays, p => p.IsBomb);
    }

    /// <summary>The quick check for "nobody can beat this" agrees with listing every play that could.</summary>
    [Fact]
    public void Outstanding_knows_which_plays_nobody_can_beat()
    {
        for (int seed = 0; seed < 60; seed++)
        {
            var pack = RfCards.ShuffledPack(new Random(seed));
            var hand = pack.Take(16).ToList();
            var unseen = pack.Skip(16).Take(6 + seed % 26).ToList();
            var outstanding = new RfBot.Outstanding(unseen);
            foreach (var p in RfCombos.Plays(hand))
                Assert.Equal(RfCombos.Beating(unseen, p).Count == 0, outstanding.IsSure(p));
        }
    }

    /// <summary>The look-ahead's quick answers and leads are always allowed, and it answers exactly when the rules say a player must.</summary>
    [Fact]
    public void Expert_answers_when_it_must_and_only_makes_legal_plays()
    {
        // Real cards from the hand for so many of each rank.
        static List<int> Cards(List<int> hand, ulong counts) =>
            hand.GroupBy(RfCards.Rank).SelectMany(g => g.Take(RfExpert.Held(counts, g.Key))).ToList();
        var leader = new RfExpert.Leader();
        int answered = 0, passed = 0;
        for (int seed = 0; seed < 1500; seed++)
        {
            var pack = RfCards.ShuffledPack(new Random(seed));
            var mine = pack.Take(1 + seed % 16).ToList();
            var next = pack.Skip(16).Take(1 + seed / 16 % 3).ToList();
            var before = pack.Skip(32).ToList();
            ulong hand = RfExpert.HandOf(mine);
            Assert.Equal(mine.Count, RfExpert.Size(hand));

            var g = new RfGame(new RfSettings(), new Random(1));
            g.StartWithHands([mine, next, before], 0);
            var (cards, play) = leader.Lead(hand, mine.Count, next.Count, next.Count);
            var lead = g.CheckPlay(0, Cards(mine, cards));
            Assert.NotNull(lead);
            Assert.Equal(play, RfExpert.Play.Of(lead));

            foreach (var last in RfCombos.Plays(before).Where(p => p.Cards.Count < before.Count).DistinctBy(RfExpert.Play.Of))
            {
                g = new RfGame(new RfSettings(), new Random(1));
                g.StartWithHands([mine, next, before], 2);
                // Not every play is allowed with the player after them on one card.
                if (!g.Apply(2, new RfAction(RfActionType.Play, last.Cards))) continue;
                (cards, play) = RfExpert.Answer(hand, RfExpert.Play.Of(last), next.Count == 1);
                Assert.Equal(g.CanBeat(0), cards != 0);
                if (cards == 0) { passed++; continue; }
                answered++;
                var answer = g.CheckPlay(0, Cards(mine, cards));
                Assert.NotNull(answer);
                Assert.Equal(play, RfExpert.Play.Of(answer));
            }
        }
        Assert.True(answered > 1000 && passed > 1000);
    }

    /// <summary>Difficult doesn't look at the others' cards: swapping them around changes nothing.</summary>
    [Fact]
    public void Difficult_decides_from_what_it_can_see()
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var pack = RfCards.ShuffledPack(new Random(seed));
            RfAction Decide(params int[] order)
            {
                var g = new RfGame(new RfSettings(), new Random(1));
                g.StartWithHands(order.Select(k => pack.Skip(k * 16).Take(16).ToList()).ToArray(), 0);
                return RfBot.Decide(g, 0, RfLevel.Difficult, new Random(3));
            }
            Assert.Equal(Decide(0, 1, 2).Cards, Decide(0, 2, 1).Cards);
        }
    }

    [Fact]
    [Trait("Category", "Strength")]   // statistical: skipped by Deploy/build-release.ps1
    public void One_difficult_player_gains_against_two_medium()
    {
        const int deals = 1800;
        int points = 0;
        Parallel.For(0, deals, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            int me = i % 3;
            var rng = new Random(i);
            var g = new RfGame(new RfSettings { Deals = 1 }, new Random(i / 3));   // each deal from every seat
            g.StartMatch();
            while (g.Phase == RfPhase.Playing)
                Assert.True(g.Apply(g.CurrentSeat, RfBot.Decide(g, g.CurrentSeat, g.CurrentSeat == me ? RfLevel.Difficult : RfLevel.Medium, rng)));
            Interlocked.Add(ref points, g.LastResult!.Changes[me]);
        });
        Assert.True(points > deals * 3, $"{(double)points / deals:0.00} points a deal");
    }
}
