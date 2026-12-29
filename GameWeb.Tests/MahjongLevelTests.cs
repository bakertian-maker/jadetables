using GameWeb.Games.Mahjong;
using GameWeb.Games.Sichuan;
using GameWeb.Games.Taiwanese;

namespace GameWeb.Tests;

/// <summary>The three computer levels of the Hong Kong, Taiwanese and Sichuan games.</summary>
public class MahjongLevelTests
{
    // Seats 0 and 2 play one level, 1 and 3 the other; every deal is played twice with the seats swapped.
    static int Lead(MjLevel a, MjLevel b, int deals, Func<int, Func<int, MjLevel>, int[]> play)
    {
        var leads = new int[deals];
        Parallel.For(0, deals, i =>
        {
            for (int swap = 0; swap < 2; swap++)
            {
                int o = swap;
                var scores = play(100 + i, s => (s + o) % 2 == 0 ? a : b);
                Assert.Equal(0, scores.Sum());
                leads[i] += scores.Where((_, s) => (s + o) % 2 == 0).Sum();
            }
        });
        return leads.Sum();
    }

    static int[] HongKong(int seed, Func<int, MjLevel> level)
    {
        var g = new MahjongGame(new MjSettings(), new Random(seed));
        var rng = new Random(seed);
        g.StartMatch();
        for (int step = 0; g.Phase != MjPhase.MatchOver; step++)
        {
            Assert.True(step < 20000, "The match never ended");
            if (g.Phase == MjPhase.HandOver) { for (int s = 0; s < 4; s++) g.Apply(s, new MjAction(MjActionType.Ready)); continue; }
            int seat = g.Phase == MjPhase.Turn ? g.CurrentSeat : g.PendingClaimSeats().First();
            var action = MahjongBot.Decide(g, seat, level(seat), rng);
            Assert.True(g.Apply(seat, action), $"{level(seat)} move refused: {action}");
        }
        return g.Players.Select(p => p.Score).ToArray();
    }

    static int[] Taiwanese(int seed, Func<int, MjLevel> level)
    {
        var g = new TwGame(new TwSettings(), new Random(seed));
        var rng = new Random(seed);
        g.StartMatch();
        for (int step = 0; g.Phase != MjPhase.MatchOver; step++)
        {
            Assert.True(step < 20000, "The match never ended");
            if (g.Phase == MjPhase.HandOver) { for (int s = 0; s < 4; s++) g.Apply(s, new MjAction(MjActionType.Ready)); continue; }
            int seat = g.Phase == MjPhase.Turn ? g.CurrentSeat : g.PendingClaimSeats().First();
            var action = TwBot.Decide(g, seat, level(seat), rng);
            Assert.True(g.Apply(seat, action), $"{level(seat)} move refused: {action}");
        }
        return g.Players.Select(p => p.Score).ToArray();
    }

    static int[] Sichuan(int seed, Func<int, MjLevel> level)
    {
        var g = new ScGame(new ScSettings(), new Random(seed));
        var rng = new Random(seed);
        g.StartMatch();
        for (int step = 0; g.Phase != ScPhase.MatchOver; step++)
        {
            Assert.True(step < 20000, "The match never ended");
            if (g.Phase == ScPhase.HandOver) { for (int s = 0; s < 4; s++) g.Apply(s, new ScAction(ScActionType.Ready)); continue; }
            int seat = g.Phase switch
            {
                ScPhase.ChooseMissing => Enumerable.Range(0, 4).First(s => g.Players[s].Missing < 0),
                ScPhase.Turn => g.CurrentSeat,
                _ => g.PendingClaimSeats().First(),
            };
            var action = ScBot.Decide(g, seat, level(seat), rng);
            Assert.True(g.Apply(seat, action), $"{level(seat)} move refused: {action}");
        }
        return g.Players.Select(p => p.Score).ToArray();
    }

    [Fact]
    public void Hong_Kong_difficult_beats_beginner() => Assert.True(Lead(MjLevel.Difficult, MjLevel.Beginner, 12, HongKong) > 0);

    [Fact]
    public void Taiwanese_difficult_beats_beginner() => Assert.True(Lead(MjLevel.Difficult, MjLevel.Beginner, 12, Taiwanese) > 0);

    [Fact]
    public void Sichuan_difficult_beats_beginner() => Assert.True(Lead(MjLevel.Difficult, MjLevel.Beginner, 20, Sichuan) > 0);

    [Fact]
    public void Medium_plays_legally_in_every_game()
    {
        Lead(MjLevel.Medium, MjLevel.Difficult, 2, HongKong);
        Lead(MjLevel.Medium, MjLevel.Difficult, 2, Taiwanese);
        Lead(MjLevel.Medium, MjLevel.Difficult, 2, Sichuan);
    }

    [Fact]
    public void Careless_discards_stay_within_what_is_allowed()
    {
        var rng = new Random(1);
        int[] hand = [0, 1, 2, 9, 9, 13, 20], allowed = [9, 13];
        for (int i = 0; i < 200; i++)
            Assert.Contains(MjSlips.CarelessDiscard(1, allowed, hand, c => HandAnalyzer.Shanten(c, 2), rng)!.Value, allowed);
        Assert.Null(MjSlips.CarelessDiscard(0, allowed, hand, c => HandAnalyzer.Shanten(c, 2), rng));
    }
}
