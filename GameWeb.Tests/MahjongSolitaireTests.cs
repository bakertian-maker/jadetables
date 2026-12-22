using GameWeb.Games.Mahjong;
using GameWeb.Games.MahjongSolitaire;

namespace GameWeb.Tests;

public class MahjongSolitaireTests
{
    [Fact]
    public void APartialCoverBlocksAndBothSidesMustBeBlockedToTrapATile()
    {
        TilePosition[] positions = [new(2, 2, 0), new(0, 1, 0), new(4, 3, 0), new(3, 3, 1)];
        bool[] occupied = [true, true, true, true];

        Assert.False(SolitaireGame.IsFree(positions, occupied, 0));
        occupied[1] = false;
        Assert.False(SolitaireGame.IsFree(positions, occupied, 0));
        occupied[3] = false;
        Assert.True(SolitaireGame.IsFree(positions, occupied, 0));
        occupied[1] = true;
        Assert.False(SolitaireGame.IsFree(positions, occupied, 0));
        occupied[2] = false;
        Assert.True(SolitaireGame.IsFree(positions, occupied, 0));
    }

    [Fact]
    public void GeneratedDealsHaveFourOfEachFaceAndCanBeCleared()
    {
        for (var seed = 0; seed < 50; seed++)
        {
            var game = SolitaireGame.Deal(new Random(seed), out var solution);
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

    [Fact]
    public void UndoRestoresThePairAndRestartRestoresTheOriginalDeal()
    {
        var game = SolitaireGame.Deal(new Random(42), out var solution);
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
}
