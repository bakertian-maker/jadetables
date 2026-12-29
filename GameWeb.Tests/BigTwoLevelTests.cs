using GameWeb.Games.BigTwo;
using Xunit.Abstractions;

namespace GameWeb.Tests;

/// <summary>How strong the Big Two computer players are, and that they play fair.</summary>
public class BigTwoLevelTests(ITestOutputHelper output)
{
    [Fact]
    public void Difficult_TakesPointsOffMediumPlayers()
    {
        long total = 0;
        const int deals = 240;
        for (int d = 0; d < deals; d++)
        {
            var g = new BtGame(new BtSettings { Deals = 1 }, new Random(1000 + d / 4));
            g.StartMatch();
            var rng = new Random(d);
            int strong = d % BtGame.Players;   // each deal is played once from every seat
            while (g.Phase == BtPhase.Playing)
                Assert.True(g.Apply(g.CurrentSeat, BtBot.Decide(g, g.CurrentSeat, g.CurrentSeat == strong ? BtLevel.Difficult : BtLevel.Medium, rng)));
            total += g.Scores[strong];
        }
        double average = (double)total / deals;
        output.WriteLine($"Difficult vs three Medium: {average:+0.00;-0.00} points per deal");
        Assert.True(average > 1.5, $"Difficult averaged {average:0.00} points a deal against Medium players");
    }

    /// <summary>Its choice stays the same when the other players' cards are swapped round, because it can't see them.</summary>
    [Fact]
    public void Difficult_NeverLooksAtOtherHands()
    {
        for (int seed = 0; seed < 12; seed++)
        {
            var g = new BtGame(new BtSettings { Deals = 1 }, new Random(seed));
            g.StartMatch();
            for (int i = 0; i < 6 + seed && g.Phase == BtPhase.Playing; i++)
                g.Apply(g.CurrentSeat, BtBot.Decide(g, g.CurrentSeat, BtLevel.Medium, new Random(i)));
            if (g.Phase != BtPhase.Playing) continue;
            int me = g.CurrentSeat;
            var before = BtBot.Decide(g, me, BtLevel.Difficult, new Random(1));

            var others = Enumerable.Range(0, BtGame.Players).Where(s => s != me).ToList();
            var cards = others.SelectMany(s => g.Hands[s]).ToArray();
            new Random(seed + 50).Shuffle(cards);
            int next = 0;
            foreach (int s in others)
                for (int i = 0; i < g.Hands[s].Count; i++) g.Hands[s][i] = cards[next++];

            var after = BtBot.Decide(g, me, BtLevel.Difficult, new Random(1));
            Assert.Equal(before.Type, after.Type);
            Assert.Equal(before.Cards ?? [], after.Cards ?? []);
        }
    }

    /// <summary>The look-ahead splits hands with its own, faster method: it must find plans as good as the full search.</summary>
    [Fact]
    public void FastPlansAreAsGoodAsTheFullSearch()
    {
        var rng = new Random(9);
        var plan = new BtExpert.Plan();
        for (int i = 0; i < 400; i++)
        {
            var hand = BtCards.ShuffledPack(rng).Take(1 + i % BtGame.HandSize).ToList();
            ulong all = BtBot.MaskOf(hand);
            plan.Make(all);
            Assert.Equal(new BtBot.Planner(hand, BtBot.StaticControl).Cost(all), plan.Cost, 6);
            var plays = plan.Plays.Take(plan.Count).ToList();
            Assert.Equal(hand.Count, plays.Sum(p => p.Size));
            Assert.Equal(all, plays.Aggregate(0UL, (m, p) => m | p.Cards));
        }
    }
}
