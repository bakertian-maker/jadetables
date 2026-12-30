using GameWeb.Games.Guandan;

namespace GameWeb.Tests;

/// <summary>How cards that can be read in several ways count, and what the computer players and hints do with them.</summary>
public class GuandanPlayTests
{
    [Theory]
    [InlineData("3S 4H 5C 6D 7S", "5C 6C 7C 8C 9C", GdKind.StraightFlush, 9)]   // never wasted as a plain straight
    [InlineData("5S 5H 5C 3D 3S", "9S 9D JS JD 2H", GdKind.FullHouse, 11)]       // three jacks, not three nines
    [InlineData("3S 4H 5C 6D 7S", "5S 6D 7C 8C 2H", GdKind.Straight, 9)]         // the wild card goes on top
    [InlineData("3S 3H 4C 4D 5S 5H", "4S 4D 5C 5D 2H 2H", GdKind.Tube, 6)]
    [InlineData("KS KH KC 3D 3S", "9S 9H 9C 9D 2H", GdKind.Bomb, 9)]
    public void Following_ReadsCardsAsTheirStrongestPlay(string last, string mine, GdKind kind, int rank)
    {
        var combo = Gd.Read(mine, last: Gd.Read(last))!;
        Assert.Equal(kind, combo.Kind);
        Assert.Equal(rank, combo.Rank);
    }

    /// <summary>What a hand is said to hold is what those cards count as when they are played.</summary>
    [Fact]
    public void Plays_AreWhatTheCardsCountAs()
    {
        var rng = new Random(6);
        for (int i = 0; i < 60; i++)
        {
            int level = 2 + i % 13;
            var hand = GdCards.ShuffledPack(rng).OrderByDescending(c => i % 2 == 0 && GdCards.IsWild(c, level)).Take(27).ToList();
            var plays = GdCombos.Plays(hand, level);
            foreach (var p in plays.Where(p => !p.IsBomb))
                Assert.DoesNotContain(GdCombos.Interpret(p.Cards, level), c => c.IsBomb);
            var last = plays.First(p => !p.IsBomb);
            foreach (var p in GdCombos.Beating(hand, level, last))
            {
                var read = GdCombos.Read(p.Cards, level, last)!;
                Assert.Equal((p.Kind, p.Rank), (read.Kind, read.Rank));
            }
        }
    }

    [Fact]
    public void APlainStraight_IsFoundBesideAStraightFlush()
    {
        var plays = GdCombos.Plays(Gd.Cs("5C 6C 7C 8C 9C 7D"), 2);
        var plain = Assert.Single(plays, p => p.Kind == GdKind.Straight);
        Assert.Contains(plain.Cards, c => GdCards.Suit(c) == 3);
        Assert.Contains(plays, p => p.Kind == GdKind.StraightFlush);
        // With no other suit to use, there is only the straight flush.
        Assert.DoesNotContain(GdCombos.Plays(Gd.Cs("5C 6C 7C 8C 9C"), 2), p => p.Kind == GdKind.Straight);
    }

    [Theory]
    [InlineData("3S", 1)]
    [InlineData("3S 3H", 1)]
    [InlineData("3S 3H 3C 5D 5S", 1)]             // a full house
    [InlineData("3S 3H 3C 5D 5S 7D 7S", 2)]       // and a pair left over
    [InlineData("3S 3H 3C 4S 4H 4C 7D 7S", 2)]    // a full house and a three
    [InlineData("3S 4H 5C 6D 7S", 1)]
    [InlineData("AS 3S 4H 5C 2D", 1)]             // the ace low; 2 is not the level here
    [InlineData("9S 9H 9C 9D", 0.6)]
    [InlineData("4S 5H 7D 8S 6H", 1)]             // level 6: the wild card fills the gap
    public void Cost_CountsThePlaysAHandNeeds(string hand, double cost) => Assert.Equal(cost, GdBot.Cost(Gd.Cs(hand), 6), 6);

    [Theory]
    [InlineData(GdLevel.Beginner, 12)]
    [InlineData(GdLevel.Medium, 12)]
    [InlineData(GdLevel.Difficult, 12)]
    public void ComputerPlayers_FinishRounds_WithLegalPlays(GdLevel level, int rounds)
    {
        for (int seed = 0; seed < rounds; seed++)
        {
            var rng = new Random(seed);
            var g = new GdGame(new GdSettings(), new Random(seed));
            g.StartMatch();
            for (int step = 0; step < 1000 && g.RoundNumber < 3; step++)
            {
                int seat = g.Phase switch
                {
                    GdPhase.Tribute => Enumerable.Range(0, 4).First(s => g.PendingReturn(s) is not null),
                    GdPhase.RoundOver => Array.IndexOf(g.Ready, false),
                    _ => g.CurrentSeat,
                };
                Assert.True(g.Apply(seat, GdBot.Decide(g, seat, level, rng)));
            }
            Assert.Equal(3, g.RoundNumber);
        }
    }

    [Fact]
    public void Hint_IsAlwaysALegalMove_AndOnlyOnMyTurn()
    {
        using var room = new GdRoom("GDHNT", new GdRoomSettings { TurnSeconds = 0 });
        string[] ids = ["a", "b", "c", "d"];
        foreach (var id in ids) room.Connect(id, id);
        Assert.Null(room.Hint("a"));
        Assert.True(room.Start("a"));
        for (int step = 0; step < 60 && room.GetView("a").Phase == GdPhase.Playing; step++)
        {
            var id = ids.Single(x => room.GetView(x).MyTurn);
            Assert.All(ids.Where(x => x != id), x => Assert.Null(room.Hint(x)));
            var hint = room.Hint(id)!;
            Assert.Equal(hint.Cards ?? [], room.Hint(id)!.Cards ?? []);   // the same answer when asked again
            Assert.True(room.Act(id, hint));
        }
        Assert.Null(room.Hint("a stranger"));
    }
}
