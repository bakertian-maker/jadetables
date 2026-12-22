using GameWeb.Games.Gomoku;

namespace GameWeb.Tests;

public class GomokuGameTests
{
    static GmGame Play(string moves)
    {
        var g = new GmGame();
        g.PlayForTest(moves);
        return g;
    }

    [Fact]
    public void NamesPointsFromTheBottomLeft()
    {
        Assert.Equal("H8", GmGame.Name(GmGame.Center));
        Assert.Equal("A1", GmGame.Name(GmGame.CellAt(14, 0)));
        Assert.Equal("O15", GmGame.Name(GmGame.CellAt(0, 14)));
        Assert.Equal(GmGame.Center, GmGame.Parse("H8"));
    }

    [Fact]
    public void BlackMovesFirstAndTurnsAlternate()
    {
        var g = new GmGame();
        Assert.Equal(GmSide.Black, g.ToMove);
        Assert.False(g.Place(GmSide.White, GmGame.Center));
        Assert.True(g.Place(GmSide.Black, GmGame.Center));
        Assert.Equal(GmSide.White, g.ToMove);
        Assert.False(g.Place(GmSide.White, GmGame.Center));   // occupied
    }

    [Theory]
    [InlineData("H8 A1 I8 A2 J8 A3 K8 A4 L8")]            // across
    [InlineData("H8 A1 H9 A2 H10 A3 H11 A4 H12")]         // down
    [InlineData("H8 A1 I9 A2 J10 A3 K11 A4 L12")]         // diagonal
    [InlineData("H8 A1 G9 A2 F10 A3 E11 A4 D12")]         // other diagonal
    public void FiveInARowWins(string moves)
    {
        var g = Play(moves);
        Assert.Equal(GmSide.Black, g.Winner);
        Assert.Equal(GmEnd.Five, g.End);
        Assert.Equal(5, g.WinningLine.Count);
        Assert.False(g.Place(GmSide.White, GmGame.Parse("O15")));
    }

    [Fact]
    public void SixInARowAlsoWins()
    {
        // Black has H8-I8-J8 and L8-M8; filling K8 makes six.
        var g = Play("H8 A1 I8 A3 J8 A5 L8 A7 M8 A9 K8");
        Assert.Equal(GmSide.Black, g.Winner);
        Assert.Equal(6, g.WinningLine.Count);
    }

    [Fact]
    public void FourIsNotAWin()
    {
        var g = Play("H8 A1 I8 A2 J8 A3 K8");
        Assert.False(g.IsOver);
    }

    [Fact]
    public void ResigningLoses()
    {
        var g = Play("H8");
        Assert.True(g.Resign(GmSide.White));
        Assert.Equal(GmSide.Black, g.Winner);
        Assert.Equal(GmEnd.Resigned, g.End);
        Assert.Equal("H8", g.MovesText());
    }
}

public class GomokuShapeTests
{
    static GmShape Shape(string row, int at, byte stone = 1)
    {
        // Lays out a row on line 8: 'x' own, 'o' other, '.' empty, from column A.
        var b = new byte[GmGame.Cells];
        for (int i = 0; i < row.Length; i++)
            b[GmGame.CellAt(7, i)] = row[i] switch { 'x' => stone, 'o' => (byte)(3 - stone), _ => (byte)0 };
        return GmShapes.ShapeAt(b, 7, at, 0, stone);
    }

    [Theory]
    [InlineData("...xxxx....", 2, GmShape.Five)]
    [InlineData("...xxx.....", 2, GmShape.OpenFour)]
    [InlineData("o..xxx.....", 2, GmShape.OpenFour)]
    [InlineData("oxxx.......", 4, GmShape.Four)]
    [InlineData("..xx.xx....", 4, GmShape.Five)]
    [InlineData("..x.xx.....", 6, GmShape.Four)]
    [InlineData("...xx......", 5, GmShape.OpenThree)]
    [InlineData("...x.x.....", 4, GmShape.OpenThree)]
    [InlineData("oxx........", 3, GmShape.Three)]
    [InlineData("o.xx..o....", 1, GmShape.Three)]
    [InlineData("o.xx.o.....", 1, GmShape.None)]
    [InlineData("...x.......", 4, GmShape.OpenTwo)]
    public void ReadsShapes(string row, int at, GmShape shape) => Assert.Equal(shape, Shape(row, at));

    [Fact]
    public void FourAndOpenThreeScoresAsAWinningThreat()
    {
        // Black: H8 I8 J8 across (and K8 would be a four), plus K9 K10 down; K8 makes four + open three.
        var g = new GmGame();
        g.PlayForTest("H8 A1 I8 A15 G8 O1 K9 O15 K10 A8");
        Assert.True(GmShapes.Score(g.Board, GmGame.Parse("K8"), 1) >= GmShapes.FourThreeScore);
    }
}

public class GomokuBotTests
{
    [Theory]
    [InlineData(GmLevel.Beginner)]
    [InlineData(GmLevel.Medium)]
    [InlineData(GmLevel.Difficult)]
    public void TakesAFive(GmLevel level)
    {
        var g = new GmGame();
        g.PlayForTest("H8 A1 I8 A2 J8 A3 K8 B5");
        int move = GmBot.ChooseMove(g, level, new Random(1));
        Assert.Contains(GmGame.Name(move), new[] { "G8", "L8" });
    }

    [Theory]
    [InlineData(GmLevel.Medium)]
    [InlineData(GmLevel.Difficult)]
    public void BlocksAnOpenThree(GmLevel level)
    {
        // Black has H8 I8 J8 open; White to move must stop it (G8, K8, or the far points F8 / L8).
        var g = new GmGame();
        g.PlayForTest("H8 A1 I8 A15 J8");
        int move = GmBot.ChooseMove(g, level, new Random(1));
        Assert.Contains(GmGame.Name(move), new[] { "G8", "K8", "F8", "L8" });
    }

    [Theory]
    [InlineData(GmLevel.Medium)]
    [InlineData(GmLevel.Difficult)]
    public void BlocksAFour(GmLevel level)
    {
        var g = new GmGame();
        g.PlayForTest("H8 G8 I8 A15 J8 O1 K8");
        Assert.Equal("L8", GmGame.Name(GmBot.ChooseMove(g, level, new Random(1))));
    }

    [Theory]
    [InlineData(GmLevel.Beginner)]
    [InlineData(GmLevel.Medium)]
    [InlineData(GmLevel.Difficult)]
    public void PlaysWholeGames(GmLevel level)
    {
        for (int seed = 0; seed < 2; seed++)
        {
            var g = new GmGame();
            var rng = new Random(seed);
            while (!g.IsOver) Assert.True(g.Place(g.ToMove, GmBot.ChooseMove(g, level, rng)));
            Assert.True(g.Winner is not null || g.End == GmEnd.BoardFull);
        }
    }
}
