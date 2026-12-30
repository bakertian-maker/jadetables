using GameWeb.Games.Mahjong;
using GameWeb.Games.MahjongSolitaire;

namespace GameWeb.Tests;

public class MahjongSolitaireTests
{
    public static TheoryData<string> Layouts => ["turtle", "tower"];

    static SolitaireLayout Layout(string name) => SolitaireLayout.Named(name)!;

    static int At(SolitaireLayout layout, int x, int y, int z) => layout.Positions.ToList().IndexOf(new(x, y, z));

    [Fact]
    public void APartialCoverBlocksAndBothSidesMustBeBlockedToTrapATile()
    {
        var layout = SolitaireLayout.Turtle;
        var present = new bool[136];
        // The tile beside the head: the head lies half a row lower on its left.
        int tile = At(layout, 2, 6, 0), head = At(layout, 0, 7, 0), right = At(layout, 4, 6, 0);
        present[tile] = present[head] = present[right] = true;
        Assert.False(layout.IsFree(present, tile));
        present[head] = false;
        Assert.True(layout.IsFree(present, tile));
        present[head] = true;
        present[right] = false;
        Assert.True(layout.IsFree(present, tile));

        // The cap covers a quarter of each of the four tiles under it.
        int under = At(layout, 12, 6, 3), cap = At(layout, 13, 7, 4);
        present[under] = present[cap] = true;
        Assert.False(layout.IsFree(present, under));
        Assert.True(layout.IsCovered(present, under));
        present[cap] = false;
        Assert.True(layout.IsFree(present, under));
    }

    [Theory, MemberData(nameof(Layouts))]
    public void GeneratedDealsHaveFourOfEachFaceAndCanBeCleared(string name)
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var game = SolitaireGame.Deal(Layout(name), seed, out var solution);
            Assert.Equal(136, game.Remaining);
            Assert.Equal(136, game.Positions.Distinct().Count());
            var counts = Tiles.ToCounts(Enumerable.Range(0, game.Remaining).Select(game.KindAt));
            Assert.All(counts, count => Assert.Equal(4, count));

            foreach (var pair in solution)
                Assert.True(game.TryRemove(pair.First, pair.Second));

            Assert.Equal(0, game.Remaining);
            Assert.Null(game.FindMatch());
        }
    }

    [Theory, MemberData(nameof(Layouts))]
    public void TheFallbackOrderClearsTheLayout(string name)
    {
        var layout = Layout(name);
        var present = Enumerable.Repeat(true, 136).ToArray();
        foreach (var (first, second) in SolitaireGame.SymmetricSolution(layout))
        {
            Assert.True(layout.IsFree(present, first) && layout.IsFree(present, second));
            present[first] = present[second] = false;
        }
        Assert.DoesNotContain(true, present);
    }

    [Theory, MemberData(nameof(Layouts))]
    public void EveryTileRestsOnTilesOrTheTable(string name)
    {
        var layout = Layout(name);
        Assert.All(layout.Positions.Where(p => p.Layer > 0), p =>
            Assert.Equal(4, layout.Positions.Where(o => o.Layer == p.Layer - 1).Sum(o => Math.Max(0, 2 - Math.Abs(o.X - p.X)) * Math.Max(0, 2 - Math.Abs(o.Y - p.Y)))));
    }

    [Fact]
    public void UndoRestoresThePairAndRestartRestoresTheOriginalDeal()
    {
        var game = SolitaireGame.Deal(SolitaireLayout.Turtle, 42, out var solution);
        var first = solution[0];
        Assert.False(game.TryRemove(first.First, first.First));
        Assert.True(game.TryRemove(first.First, first.Second));
        Assert.False(game.TryRemove(first.First, first.Second));
        Assert.False(game.IsPresent(first.First));
        Assert.Equal(134, game.Remaining);
        game.Undo();
        Assert.True(game.IsFree(first.First));
        Assert.True(game.IsFree(first.Second));
        Assert.False(game.CanUndo);

        foreach (var pair in solution.Take(3))
            Assert.True(game.TryRemove(pair.First, pair.Second));
        game.Restart();
        Assert.Equal(136, game.Remaining);
        Assert.False(game.CanUndo);
        Assert.NotNull(game.FindMatch());
        foreach (var pair in solution)
            Assert.True(game.TryRemove(pair.First, pair.Second));
    }

    /// <summary>Takes any free pair, as a careless player does.</summary>
    static void Wander(SolitaireGame game, Random random, int pairs)
    {
        for (int n = 0; n < pairs; n++)
        {
            var free = Enumerable.Range(0, 136).Where(game.IsFree).ToList();
            var all = free.SelectMany(a => free.Where(b => b > a && game.KindAt(a) == game.KindAt(b)).Select(b => (a, b))).ToList();
            if (all.Count == 0) return;
            var (first, second) = all[random.Next(all.Count)];
            Assert.True(game.TryRemove(first, second));
        }
    }

    [Theory, MemberData(nameof(Layouts))]
    public void FollowingTheHintsClearsTheBoard(string name)
    {
        int promised = 0;
        for (int seed = 0; seed < 12; seed++)
        {
            var game = SolitaireGame.Deal(Layout(name), seed);
            Wander(game, new Random(seed), 8);
            if (game.Hint() is not { Solvable: true }) continue;
            promised++;
            while (game.Hint() is { } hint) Assert.True(game.TryRemove(hint.Pair.First, hint.Pair.Second));
            Assert.Equal(0, game.Remaining);
        }
        Assert.True(promised >= 6, $"only {promised} of 12");
    }

    [Fact]
    public void AStuckBoardCanBeShuffledClearedAndUndone()
    {
        int shuffled = 0;
        for (int seed = 0; seed < 40; seed++)
        {
            var game = SolitaireGame.Deal(SolitaireLayout.Tower, seed);
            Wander(game, new Random(seed), 68);
            if (game.Remaining == 0) continue;
            Assert.Null(game.Hint());
            var before = Enumerable.Range(0, 136).Select(game.KindAt).ToArray();
            if (!game.Shuffle(seed)) continue;
            shuffled++;
            var left = Enumerable.Range(0, 136).Where(game.IsPresent).ToList();
            Assert.Equal(left.Select(i => before[i]).Order(), left.Select(game.KindAt).Order());

            // The saved text brings the same board back.
            var again = SolitaireGame.Load(game.Saved)!;
            Assert.Equal(left.Select(game.KindAt), left.Select(again.KindAt));
            Assert.Equal(game.Remaining, again.Remaining);

            game.Undo();
            Assert.Equal(before, Enumerable.Range(0, 136).Select(game.KindAt));
            while (again.Hint() is { } hint) Assert.True(again.TryRemove(hint.Pair.First, hint.Pair.Second));
            Assert.Equal(0, again.Remaining);
        }
        Assert.True(shuffled >= 10, $"only {shuffled} shuffled");
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("2;turtle;5;")]
    [InlineData("1;square;5;")]
    [InlineData("1;turtle;x;")]
    [InlineData("1;turtle;5;0-0")]
    [InlineData("1;turtle;5;4-999")]
    [InlineData("1;turtle;5;sx")]
    public void ASavedTextThatIsNoGameIsLeftAlone(string? saved) => Assert.Null(SolitaireGame.Load(saved));
}
