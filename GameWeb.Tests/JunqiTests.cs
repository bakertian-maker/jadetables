using GameWeb.Games.Junqi;

namespace GameWeb.Tests;

public class JunqiBoardTests
{
    static int C(int row, int col) => JqBoard.Cell(row, col);

    [Fact]
    public void EachSide_Has25Posts_AndNoCampsToStartIn()
    {
        foreach (var side in new[] { JqSide.Red, JqSide.Blue })
        {
            var cells = JqBoard.SetupCells(side);
            Assert.Equal(25, cells.Count);
            Assert.All(cells, c => Assert.False(JqBoard.IsCamp(c)));
            Assert.All(cells, c => Assert.Equal(side, JqBoard.HalfOf(c)));
            Assert.Equal(2, cells.Count(JqBoard.IsHq));
        }
        Assert.Equal(25, JqBoard.Types.Sum(JqBoard.StartCount));
    }

    [Fact]
    public void Mountains_BlockColumnsOneAndThree()
    {
        Assert.DoesNotContain(C(6, 1), JqBoard.Roads(C(5, 1)));
        Assert.DoesNotContain(C(6, 3), JqBoard.Roads(C(5, 3)));
        Assert.Contains(C(6, 0), JqBoard.Rails(C(5, 0)));
        Assert.Contains(C(6, 2), JqBoard.Rails(C(5, 2)));
        Assert.Contains(C(6, 4), JqBoard.Rails(C(5, 4)));
    }

    [Fact]
    public void Camps_JoinTheirDiagonals()
    {
        Assert.Contains(C(6, 0), JqBoard.Roads(C(7, 1)));
        Assert.Contains(C(9, 1), JqBoard.Roads(C(8, 2)));
        Assert.DoesNotContain(C(7, 0), JqBoard.Roads(C(6, 1)));   // not a camp: no diagonal
    }

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    public void RandomLayouts_AreValid(int seed)
    {
        var rng = new Random(seed);
        for (int i = 0; i < 50; i++)
        {
            Assert.True(JqLayouts.IsValid(JqSide.Red, JqLayouts.Random(JqSide.Red, rng)));
            Assert.True(JqLayouts.IsValid(JqSide.Blue, JqLayouts.Random(JqSide.Blue, rng)));
        }
    }

    [Theory]
    [InlineData(JqType.Marshal, JqType.Corps, JqOutcome.AttackerWins)]
    [InlineData(JqType.Platoon, JqType.Company, JqOutcome.DefenderWins)]
    [InlineData(JqType.Brigade, JqType.Brigade, JqOutcome.BothRemoved)]
    [InlineData(JqType.Bomb, JqType.Marshal, JqOutcome.BothRemoved)]
    [InlineData(JqType.Marshal, JqType.Bomb, JqOutcome.BothRemoved)]
    [InlineData(JqType.Engineer, JqType.Mine, JqOutcome.AttackerWins)]
    [InlineData(JqType.Marshal, JqType.Mine, JqOutcome.DefenderWins)]
    [InlineData(JqType.Bomb, JqType.Mine, JqOutcome.BothRemoved)]
    [InlineData(JqType.Engineer, JqType.Flag, JqOutcome.FlagCaptured)]
    public void Battles(JqType attacker, JqType defender, JqOutcome expected)
    {
        Assert.Equal(expected, JqGame.Battle(attacker, defender));
    }
}

public class JunqiGameTests
{
    static int C(int row, int col) => JqBoard.Cell(row, col);

    static JqGame Board(params (int Cell, JqSide Side, JqType Type)[] pieces)
    {
        var g = new JqGame(new Random(1));
        // Each side keeps a flag in a headquarters so games don't end for lack of one.
        var all = pieces.ToList();
        if (!all.Any(p => p.Type == JqType.Flag && p.Side == JqSide.Red)) all.Add((C(11, 1), JqSide.Red, JqType.Flag));
        if (!all.Any(p => p.Type == JqType.Flag && p.Side == JqSide.Blue)) all.Add((C(0, 3), JqSide.Blue, JqType.Flag));
        g.PlaceForTest(all);
        return g;
    }

    [Fact]
    public void Setup_SwapKeepsTheRules()
    {
        var g = new JqGame(new Random(5));
        var flag = g.FlagCell(JqSide.Red);
        int front = C(6, 0);
        Assert.False(g.Swap(JqSide.Red, flag, front));   // the flag must stay in a headquarters
        int other = JqBoard.SetupCells(JqSide.Red).First(c => JqBoard.IsHq(c) && c != flag);
        Assert.True(g.Swap(JqSide.Red, flag, other));
        Assert.Equal(other, g.FlagCell(JqSide.Red));
        Assert.False(g.Swap(JqSide.Red, C(5, 0), C(6, 0)));   // not your piece
        Assert.True(g.SetReady(JqSide.Red));
        Assert.False(g.Swap(JqSide.Red, flag, other));        // locked once ready
        Assert.Equal(JqPhase.Setup, g.Phase);
        Assert.True(g.SetReady(JqSide.Blue));
        Assert.Equal(JqPhase.Play, g.Phase);
    }

    [Fact]
    public void Engineer_TurnsCornersOnTheRailway_OthersGoStraight()
    {
        var g = Board((C(10, 2), JqSide.Red, JqType.Engineer), (C(10, 3), JqSide.Red, JqType.Brigade));
        var eng = g.Destinations(C(10, 2));
        Assert.Contains(C(10, 0), eng);
        Assert.Contains(C(1, 0), eng);     // round the corner and up the side railway
        Assert.Contains(C(10, 4), eng);    // the brigade blocks the short way, so it goes all the way round

        var brig = g.Destinations(C(10, 3));
        Assert.Contains(C(10, 4), brig);
        Assert.DoesNotContain(C(6, 4), brig);   // a corner: only engineers turn
    }

    [Fact]
    public void PiecesInCamps_CannotBeAttacked_AndHeadquartersPiecesCannotMove()
    {
        var g = Board((C(6, 0), JqSide.Red, JqType.Marshal), (C(11, 3), JqSide.Red, JqType.Corps),
                      (C(7, 1), JqSide.Blue, JqType.Platoon));
        Assert.DoesNotContain(C(7, 1), g.Destinations(C(6, 0)));
        Assert.Empty(g.Destinations(C(11, 3)));
    }

    [Fact]
    public void LosingTheMarshal_ShowsTheFlag()
    {
        var g = Board((C(6, 0), JqSide.Red, JqType.Marshal), (C(5, 0), JqSide.Blue, JqType.Bomb));
        Assert.True(g.Move(JqSide.Red, new JqMove(C(6, 0), C(5, 0))));
        Assert.Equal(JqOutcome.BothRemoved, g.LastMove!.Outcome);
        Assert.True(g.FlagShown[(int)JqSide.Red]);
        Assert.False(g.FlagShown[(int)JqSide.Blue]);
    }

    [Fact]
    public void CapturingTheFlag_WinsTheGame()
    {
        var g = Board((C(1, 3), JqSide.Red, JqType.Platoon), (C(5, 0), JqSide.Blue, JqType.Company));
        Assert.True(g.Move(JqSide.Red, new JqMove(C(1, 3), C(0, 3))));
        Assert.True(g.IsOver);
        Assert.Equal(JqSide.Red, g.Winner);
        Assert.Equal(JqEnd.FlagCaptured, g.End);
    }

    [Fact]
    public void ASideWithNoMoves_Loses()
    {
        // Blue has only a flag and a mine: once Red moves, Blue cannot move and loses.
        var g = Board((C(6, 0), JqSide.Red, JqType.Platoon), (C(1, 1), JqSide.Blue, JqType.Mine));
        Assert.True(g.Move(JqSide.Red, new JqMove(C(6, 0), C(7, 0))));
        Assert.True(g.IsOver);
        Assert.Equal(JqSide.Red, g.Winner);
        Assert.Equal(JqEnd.NoMoves, g.End);
    }

    [Fact]
    public void Bot_KnowsOnlyWhatAPlayerKnows()
    {
        var g = Board((C(6, 0), JqSide.Red, JqType.Platoon), (C(5, 0), JqSide.Blue, JqType.Marshal),
                      (C(1, 1), JqSide.Blue, JqType.Mine));
        var before = JqBot.Beliefs(g, JqSide.Red);
        int marshalId = g.At(C(5, 0))!.Id;
        Assert.NotEqual(1 << (int)JqType.Marshal, before[marshalId]);
        Assert.True(g.Move(JqSide.Red, new JqMove(C(6, 0), C(5, 0))));   // the platoon is lost
        var after = JqBot.Beliefs(g, JqSide.Red);
        Assert.Equal(0, after[marshalId] & (1 << (int)JqType.Platoon));   // it beat a platoon, so it is stronger
        Assert.NotEqual(0, after[marshalId] & (1 << (int)JqType.Marshal));
    }

    [Theory]
    [InlineData(1, JqLevel.Beginner, JqLevel.Medium)]
    [InlineData(2, JqLevel.Medium, JqLevel.Difficult)]
    [InlineData(3, JqLevel.Difficult, JqLevel.Beginner)]
    [InlineData(4, JqLevel.Difficult, JqLevel.Difficult)]
    [InlineData(5, JqLevel.Medium, JqLevel.Medium)]
    public void Bots_PlayAWholeGame(int seed, JqLevel red, JqLevel blue)
    {
        var rng = new Random(seed);
        var g = new JqGame(rng);
        g.SetReady(JqSide.Red);
        g.SetReady(JqSide.Blue);
        for (int i = 0; i < 2000 && !g.IsOver; i++)
        {
            var m = JqBot.ChooseMove(g, g.ToMove, g.ToMove == JqSide.Red ? red : blue, rng);
            Assert.NotNull(m);
            Assert.True(g.Move(g.ToMove, m!.Value));
        }
        Assert.True(g.IsOver);
    }

    [Fact]
    public void Difficult_DealsWithAPieceNextToItsFlag()
    {
        // A hidden Blue piece stands next to Red's flag and would take it next turn.
        // Red's brigade beside it must attack it rather than wander off.
        var g = Board((C(11, 1), JqSide.Red, JqType.Flag), (C(10, 0), JqSide.Red, JqType.Brigade),
                      (C(10, 1), JqSide.Blue, JqType.Company), (C(0, 3), JqSide.Blue, JqType.Flag));
        for (int seed = 0; seed < 10; seed++)
        {
            var m = JqBot.ChooseMove(g, JqSide.Red, JqLevel.Difficult, new Random(seed));
            Assert.Equal(new JqMove(C(10, 0), C(10, 1)), m);
        }
    }
}

public class JunqiRatingTests
{
    [Fact]
    public void ComputerLevels_AreOrdered() =>
        Assert.True(GameWeb.Data.Ratings.BotRating(JqLevel.Beginner) < GameWeb.Data.Ratings.BotRating(JqLevel.Medium)
            && GameWeb.Data.Ratings.BotRating(JqLevel.Medium) < GameWeb.Data.Ratings.BotRating(JqLevel.Difficult));

    [Fact]
    public void JunqiAndXiangqi_AreRated()
    {
        Assert.True(GameWeb.Data.Ratings.IsRated(GameWeb.Games.Archive.GameType.Junqi));
        Assert.True(GameWeb.Data.Ratings.IsRated(GameWeb.Games.Archive.GameType.Xiangqi));
        Assert.False(GameWeb.Data.Ratings.IsRated(GameWeb.Games.Archive.GameType.Mahjong));
    }

    [Fact]
    public void Hints_stay_the_same_until_the_next_move()
    {
        var room = new JqRoom("TEST", new JqRoomSettings { QuickPlay = true });
        room.Connect("p1", "Ann");
        Assert.Null(room.Hint("p1"));   // still arranging the pieces
        Assert.True(room.SetReady("p1"));
        for (int i = 0; i < 400 && !room.GetView("p1").MyTurn; i++) { Thread.Sleep(20); room.TickNow(); }
        var view = room.GetView("p1");
        Assert.True(view.MyTurn);
        Assert.Equal(1, view.GameNumber);
        var first = room.Hint("p1");
        Assert.NotNull(first);
        for (int i = 0; i < 5; i++) Assert.Equal(first, room.Hint("p1"));
    }
}
