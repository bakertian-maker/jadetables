using GameWeb.Games.Junqi;
using GameWeb.Games.Junqi4;

namespace GameWeb.Tests;

public class Junqi4Tests
{
    static int C(int row, int col) => J4Board.Cell(row, col);

    static J4Game Placed(int toMove, params (int Cell, int Seat, JqType Type)[] pieces)
    {
        var g = new J4Game(new Random(1));
        g.PlaceForTest(pieces, toMove);
        return g;
    }

    [Fact]
    public void Board_Has129Posts_FourArmsAndNineStations()
    {
        Assert.Equal(129, J4Board.AllPosts.Count);
        Assert.Equal(9, J4Board.CenterStations.Count);
        for (int seat = 0; seat < 4; seat++)
        {
            var cells = J4Board.SetupCells(seat);
            Assert.Equal(25, cells.Count);
            Assert.Equal(25, cells.Distinct().Count());
            Assert.All(cells, c => Assert.False(J4Board.IsCamp(c)));
            Assert.All(cells, c => Assert.Equal(seat, J4Board.ArmOf(c)));
            Assert.Equal(2, cells.Count(J4Board.IsHq));
        }
        Assert.Equal(20, J4Board.AllPosts.Count(J4Board.IsCamp));
    }

    [Fact]
    public void ArmsAreTurnedCopiesOfEachOther()
    {
        Assert.Equal(C(16, 7), J4Board.ArmCell(0, 0, 1));   // South HQ
        Assert.Equal(C(9, 16), J4Board.ArmCell(1, 0, 1));   // East HQ
        Assert.Equal(C(0, 9), J4Board.ArmCell(2, 0, 1));    // North HQ
        Assert.Equal(C(7, 0), J4Board.ArmCell(3, 0, 1));    // West HQ
        for (int seat = 0; seat < 4; seat++)
            Assert.True(J4Board.IsHq(J4Board.ArmCell(seat, 0, 3)));
    }

    [Fact]
    public void FrontRowRailway_RunsRoundTheCurvesIntoTheNextArm()
    {
        var g = Placed(0, (C(11, 8), 0, JqType.Regiment));
        var d = g.Destinations(C(11, 8));
        Assert.Contains(C(10, 11), d);   // round the curve into East's front row
        Assert.Contains(C(6, 11), d);
        Assert.Contains(C(10, 5), d);    // the other way, into West's
        Assert.DoesNotContain(C(13, 10), d);   // only an engineer turns onto another line
    }

    [Fact]
    public void Engineer_TurnsFromOneLineToAnother()
    {
        var g = Placed(0, (C(11, 8), 0, JqType.Engineer));
        var d = g.Destinations(C(11, 8));
        Assert.Contains(C(13, 10), d);
        Assert.Contains(C(8, 8), d);     // straight up into the centre
        Assert.Contains(C(1, 6), d);     // across the centre into North's arm
    }

    [Fact]
    public void CentreLine_StopsAtTheFirstPiece()
    {
        var g = Placed(0, (C(11, 8), 0, JqType.Regiment), (C(8, 8), 1, JqType.Engineer));
        var d = g.Destinations(C(11, 8));
        Assert.Contains(C(10, 8), d);
        Assert.Contains(C(8, 8), d);     // attack the blocker
        Assert.DoesNotContain(C(6, 8), d);
    }

    [Fact]
    public void Partners_CantAttackEachOther()
    {
        var g = Placed(0, (C(11, 8), 0, JqType.Marshal), (C(10, 8), 2, JqType.Engineer));
        Assert.DoesNotContain(C(10, 8), g.Destinations(C(11, 8)));
        var h = Placed(0, (C(11, 8), 0, JqType.Marshal), (C(10, 8), 1, JqType.Engineer));
        Assert.Contains(C(10, 8), h.Destinations(C(11, 8)));
    }

    [Fact]
    public void CapturingAFlag_PutsThatPlayerOut_AndClearsTheirPieces()
    {
        var g = Placed(0,
            (C(9, 15), 0, JqType.Engineer), (C(16, 7), 0, JqType.Flag),
            (C(9, 16), 1, JqType.Flag), (C(8, 13), 1, JqType.Regiment),
            (C(0, 9), 2, JqType.Flag), (C(2, 8), 2, JqType.Company),
            (C(7, 0), 3, JqType.Flag), (C(8, 3), 3, JqType.Company));
        Assert.True(g.Move(0, new J4Move(C(9, 15), C(9, 16))));
        Assert.True(g.Out[1]);
        Assert.Null(g.At(C(8, 13)));
        Assert.Equal(1, g.History[^1].Eliminated);
        Assert.Equal(JqOutcome.FlagCaptured, g.History[^1].Outcome);
        Assert.False(g.IsOver);
        Assert.Equal(2, g.ToMove);       // East is skipped
    }

    [Fact]
    public void BothOpponentsOut_WinsForTheTeam()
    {
        var g = Placed(0,
            (C(9, 15), 0, JqType.Engineer), (C(16, 7), 0, JqType.Flag),
            (C(9, 16), 1, JqType.Flag), (C(8, 13), 1, JqType.Regiment),
            (C(7, 1), 2, JqType.Company), (C(0, 9), 2, JqType.Flag),
            (C(7, 0), 3, JqType.Flag), (C(8, 3), 3, JqType.Company));
        Assert.True(g.Move(0, new J4Move(C(9, 15), C(9, 16))));
        Assert.True(g.Move(2, new J4Move(C(7, 1), C(7, 0))));
        Assert.True(g.IsOver);
        Assert.Equal(0, g.WinnerTeam);
        Assert.Equal(J4End.TeamDefeated, g.End);
        Assert.Equal([1, 3], g.OutOrder);
    }

    [Fact]
    public void APlayerWithNoMove_IsOutWhenTheirTurnComes()
    {
        var g = Placed(0,
            (C(12, 8), 0, JqType.Company), (C(16, 7), 0, JqType.Flag),
            (C(9, 16), 1, JqType.Flag), (C(9, 15), 1, JqType.Mine),
            (C(0, 9), 2, JqType.Flag), (C(2, 8), 2, JqType.Company),
            (C(7, 0), 3, JqType.Flag), (C(8, 3), 3, JqType.Company));
        Assert.True(g.Move(0, new J4Move(C(12, 8), C(11, 8))));
        Assert.True(g.Out[1]);
        Assert.Null(g.At(C(9, 15)));
        Assert.Equal(2, g.ToMove);
    }

    [Fact]
    public void Resigning_PutsJustThatPlayerOut()
    {
        var g = Placed(0,
            (C(12, 8), 0, JqType.Company), (C(16, 7), 0, JqType.Flag),
            (C(9, 16), 1, JqType.Flag), (C(8, 13), 1, JqType.Regiment),
            (C(0, 9), 2, JqType.Flag), (C(2, 8), 2, JqType.Company),
            (C(7, 0), 3, JqType.Flag), (C(8, 3), 3, JqType.Company));
        Assert.True(g.Resign(0));
        Assert.True(g.Out[0]);
        Assert.False(g.IsOver);
        Assert.Null(g.At(C(12, 8)));
        Assert.Equal(1, g.ToMove);
        Assert.True(g.Resign(2));
        Assert.True(g.IsOver);
        Assert.Equal(1, g.WinnerTeam);
    }

    [Fact]
    public void Setup_KeepsTheRules_AndStartsWhenAllFourAreReady()
    {
        var g = new J4Game(new Random(5));
        for (int seat = 0; seat < 4; seat++)
        {
            var cells = J4Board.SetupCells(seat);
            Assert.All(cells, c => Assert.True(J4Board.CanStartAt(g.At(c)!.Type, c)));
            int flag = cells.First(c => g.At(c)!.Type == JqType.Flag);
            int front = cells.First(c => J4Board.RowFromBack(c) == 5);
            Assert.False(g.Swap(seat, flag, front));
        }
        Assert.False(g.Swap(1, J4Board.SetupCells(0)[0], J4Board.SetupCells(0)[1]));   // not your pieces
        for (int seat = 0; seat < 3; seat++) g.SetReady(seat);
        Assert.Equal(J4Phase.Setup, g.Phase);
        g.SetReady(3);
        Assert.Equal(J4Phase.Play, g.Phase);
        Assert.Equal(0, g.ToMove);
    }

    [Fact]
    public void MarshalLost_ShowsThatPlayersFlag()
    {
        var g = Placed(0,
            (C(12, 8), 0, JqType.Bomb), (C(16, 7), 0, JqType.Flag),
            (C(11, 8), 1, JqType.Marshal), (C(9, 16), 1, JqType.Flag), (C(8, 13), 1, JqType.Regiment),
            (C(0, 9), 2, JqType.Flag), (C(2, 8), 2, JqType.Company),
            (C(7, 0), 3, JqType.Flag), (C(8, 3), 3, JqType.Company));
        Assert.True(g.Move(0, new J4Move(C(12, 8), C(11, 8))));
        Assert.True(g.FlagShown[1]);
        Assert.False(g.FlagShown[0]);
    }

    [Theory]
    [InlineData(JqLevel.Beginner, 3)]
    [InlineData(JqLevel.Medium, 2)]
    [InlineData(JqLevel.Difficult, 1)]
    public void ComputerGames_FinishWithOnlyLegalMoves(JqLevel level, int games)
    {
        var rng = new Random(11);
        for (int i = 0; i < games; i++)
        {
            var g = new J4Game(new Random(rng.Next()));
            for (int s = 0; s < 4; s++) Assert.True(g.SetReady(s));
            int guard = 0;
            while (!g.IsOver && guard++ < J4Game.MoveLimit + 10)
            {
                int s = g.ToMove;
                Assert.False(g.Out[s]);
                var m = J4Bot.ChooseMove(g, s, level, rng);
                Assert.NotNull(m);
                Assert.True(g.Move(s, m!.Value));
            }
            Assert.True(g.IsOver);
            if (g.WinnerTeam is int t) Assert.True(g.Out[1 - t] && g.Out[3 - t]);
        }
    }

    [Fact]
    public void Hints_stay_the_same_until_the_next_move()
    {
        var room = new J4Room("TEST", new J4RoomSettings { QuickPlay = true });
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
