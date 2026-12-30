using GameWeb.Games.DarkChess;
using GameWeb.Games.Xiangqi;

namespace GameWeb.Tests;

public class DarkChessRulesTests
{
    static DcMove M(string from, string to) => new(DcGame.Parse(from), DcGame.Parse(to));
    static bool Can(DcGame g, string from, string to) => g.LegalMoves().Contains(M(from, to));

    [Fact]
    public void ADealHasEveryPieceFaceDown()
    {
        var g = new DcGame(new Random(1));
        Assert.Equal(32, g.FaceDownCount);
        Assert.All(g.VisibleBoard(), p => Assert.Equal(DcRules.Hidden, p));
        Assert.Equal(new string("KAABBNNRRCCPPPPPkaabbnnrrccppppp".Order().ToArray()), new string(g.Deal.Order().ToArray()));
        Assert.Equal(32, g.LegalMoves().Count);
        Assert.Null(g.ColourOf(0));
    }

    [Fact]
    public void TheFirstPieceTurnedOverSetsTheColours()
    {
        for (int seed = 0; seed < 10; seed++)
        {
            var g = new DcGame(new Random(seed));
            Assert.False(g.Play(1, DcMove.Flip(5)));
            Assert.True(g.Play(0, DcMove.Flip(5)));
            Assert.Equal(Pieces.SideOf(g.At(5)), g.ColourOf(0));
            Assert.Equal(Pieces.Other(Pieces.SideOf(g.At(5))), g.ColourOf(1));
            Assert.Equal(1, g.ToMove);
            Assert.False(g.Play(1, DcMove.Flip(5)));   // already face up
        }
    }

    [Fact]
    public void NamesSquares()
    {
        Assert.Equal("a1", DcGame.Name(24));
        Assert.Equal("h4", DcGame.Name(7));
        for (int i = 0; i < DcRules.Cells; i++) Assert.Equal(i, DcGame.Parse(DcGame.Name(i)));
    }

    [Theory]
    // general > advisor > elephant > chariot > horse > cannon > soldier, except general and soldier
    [InlineData('K', "kabrnc", "p")]
    [InlineData('A', "abrncp", "k")]
    [InlineData('B', "brncp", "ka")]
    [InlineData('R', "rncp", "kab")]
    [InlineData('N', "ncp", "kabr")]
    [InlineData('C', "", "kabrncp")]
    [InlineData('P', "pk", "abrnc")]
    public void TakesFromTheNextSquareByRank(char attacker, string takes, string cannot)
    {
        foreach (var d in takes + cannot)
        {
            var g = DcGame.FromRows($"......../..{attacker}{d}..../......../........", XqSide.Red);
            Assert.Equal(takes.Contains(d), Can(g, "c3", "d3"));
        }
    }

    [Fact]
    public void PiecesMoveOneStepAndNotDiagonally()
    {
        var g = DcGame.FromRows("......../..R...../......../.......k", XqSide.Red);
        Assert.Equal(new[] { "b3", "c2", "c4", "d3" }, g.LegalMoves().Select(m => DcGame.Name(m.To)).Order());
    }

    [Fact]
    public void ACannonJumpsExactlyOnePiece()
    {
        // Over its own soldier, with gaps on both sides.
        Assert.True(Can(DcGame.FromRows("......../C..P..k./......../........", XqSide.Red), "a3", "g3"));
        // Over a face-down piece.
        Assert.True(Can(DcGame.FromRows("......../C..?..k./......../........", XqSide.Red, "p"), "a3", "g3"));
        // Nothing to jump, or two pieces in between.
        Assert.False(Can(DcGame.FromRows("......../C.....k./......../........", XqSide.Red), "a3", "g3"));
        Assert.False(Can(DcGame.FromRows("......../C.P.P.k./......../........", XqSide.Red), "a3", "g3"));
        // Not its own piece, and not one that is still face down.
        Assert.False(Can(DcGame.FromRows("......../C..P..K./......../.......k", XqSide.Red), "a3", "g3"));
        Assert.False(Can(DcGame.FromRows("......../C..P..?./......../.......k", XqSide.Red, "p"), "a3", "g3"));
    }

    [Fact]
    public void FaceDownPiecesCantBeTakenOrMoved()
    {
        var g = DcGame.FromRows("......../..K?..../......../.......k", XqSide.Red, "a");
        Assert.False(Can(g, "c3", "d3"));
        Assert.Contains(DcMove.Flip(DcGame.Parse("d3")), g.LegalMoves());
        Assert.False(g.Play(0, M("d3", "d2")));
    }

    [Fact]
    public void TakingTheLastPieceWins()
    {
        var g = DcGame.FromRows("......../..Rn..../......../........", XqSide.Red);
        Assert.True(g.Play(0, M("c3", "d3")));
        Assert.Equal(0, g.Winner);
        Assert.Equal(DcEnd.AllCaptured, g.End);
        Assert.Empty(g.LegalMoves());
    }

    [Fact]
    public void APlayerWithNoMoveLoses()
    {
        // Black's soldier in the corner is shut in by an advisor and a chariot, which it can't take.
        var g = DcGame.FromRows("pA....../......../R......./........", XqSide.Red);
        Assert.True(g.Play(0, M("a2", "a3")));
        Assert.Equal(0, g.Winner);
        Assert.Equal(DcEnd.NoMoves, g.End);
    }

    [Fact]
    public void TheSamePositionThreeTimesIsADraw()
    {
        var g = DcGame.FromRows("R......./......../......../.......r", XqSide.Red);
        string[] cycle = ["a4 b4", "h1 g1", "b4 a4", "g1 h1"];
        int plies = 0;
        while (!g.IsOver && plies < 20)
        {
            var m = cycle[plies % 4].Split(' ');
            Assert.True(g.Play(plies % 2, M(m[0], m[1])));
            plies++;
        }
        Assert.Equal(DcEnd.Repetition, g.End);
        Assert.Null(g.Winner);
        Assert.Equal(9, plies);   // the position after the first move comes up at plies 1, 5 and 9
    }

    [Fact]
    public void ResigningLosesEvenBeforeTheColoursAreKnown()
    {
        var g = new DcGame(new Random(3));
        Assert.True(g.Resign(0));
        Assert.Equal(1, g.Winner);
        Assert.NotNull(g.ColourOf(1));
        Assert.False(g.Resign(1));
    }

    [Fact]
    public void TheRecordReplaysToTheSameGame()
    {
        var rng = new Random(8);
        var g = new DcGame(rng);
        while (!g.IsOver) Assert.True(g.Play(g.ToMove, DcBot.ChooseMove(g, DcLevel.Beginner, rng)));
        var parts = g.MovesText().Split(' ');
        var again = new DcGame(parts[0].Select(Pieces.FromFenChar).ToArray());
        foreach (var m in parts.Skip(1))
            Assert.True(again.Play(again.ToMove, m.Length == 2 ? DcMove.Flip(DcGame.Parse(m)) : M(m[..2], m[3..])));
        Assert.Equal(g.End, again.End);
        Assert.Equal(g.Winner, again.Winner);
        Assert.Equal(g.VisibleBoard(), again.VisibleBoard());
    }
}

public class DarkChessBotTests
{
    [Theory]
    [InlineData(DcLevel.Beginner)]
    [InlineData(DcLevel.Medium)]
    [InlineData(DcLevel.Difficult)]
    public void PlaysWholeLegalGames(DcLevel level)
    {
        for (int seed = 0; seed < 2; seed++)
        {
            var rng = new Random(seed);
            var g = new DcGame(rng);
            while (!g.IsOver) Assert.True(g.Play(g.ToMove, DcBot.ChooseMove(g, level, rng)));
        }
    }

    [Theory]
    [InlineData("......../.p....../......../R.....R.")]
    [InlineData("A......./......p./......../.A..R...")]
    public void DifficultFinishesAWonEndgame(string rows)
    {
        // Red must corner a lone soldier that runs, before the 50-move limit and without going round in circles.
        var g = DcGame.FromRows(rows, XqSide.Red);
        var rng = new Random(3);
        while (!g.IsOver) Assert.True(g.Play(g.ToMove, DcBot.ChooseMove(g, DcLevel.Difficult, rng)));
        Assert.Equal(0, g.Winner);
    }

    [Theory]
    [InlineData(DcLevel.Medium)]
    [InlineData(DcLevel.Difficult)]
    public void TakesAFreeGeneralAndSavesItsOwn(DcLevel level)
    {
        var take = DcGame.FromRows("......../..Pk..../......../r......r", XqSide.Red);
        Assert.Equal(new DcMove(DcGame.Parse("c3"), DcGame.Parse("d3")), DcBot.ChooseMove(take, level, new Random(1)));
        // Red's general stands next to a soldier: it has to step away (or lose it).
        var save = DcGame.FromRows("......../..Kp..../......../R......r", XqSide.Red);
        Assert.Equal(DcGame.Parse("c3"), DcBot.ChooseMove(save, level, new Random(1)).From);
    }

    [Theory]
    [InlineData(DcLevel.Beginner)]
    [InlineData(DcLevel.Medium)]
    [InlineData(DcLevel.Difficult)]
    public void NeverPeeksAtFaceDownPieces(DcLevel level)
    {
        // The same visible position with the face-down pieces swapped around must get the same move.
        const string rows = "R.?c..?./.?n.A.?./?.p..?../..?.K.?r";
        string hidden = "kPabCNpbB";
        var expected = DcBot.ChooseMove(DcGame.FromRows(rows, XqSide.Red, hidden), level, new Random(5));
        for (int seed = 0; seed < 6; seed++)
        {
            var mixed = hidden.ToCharArray();
            new Random(seed).Shuffle(mixed);
            Assert.Equal(expected, DcBot.ChooseMove(DcGame.FromRows(rows, XqSide.Red, new string(mixed)), level, new Random(5)));
        }
    }
}

public class DarkChessRoomTests
{
    [Fact]
    public void TheHintStaysTheSame_AndAMoveSaysWhatItCaptured()
    {
        using var room = new DcRoom("TEST3", new DcRoomSettings { TurnSeconds = 0 });
        room.Connect("a", "Ann");
        room.Connect("b", "Ben");
        room.Start("a");
        for (int i = 0; i < 400 && !room.IsFinished; i++)
        {
            string mover = room.GetView("a").MyTurn ? "a" : "b";
            var before = room.GetView(mover);
            var hint = room.Hint(mover);
            Assert.NotNull(hint);
            Assert.Equal(hint, room.Hint(mover));
            Assert.True(room.Play(mover, hint.Value));
            var after = room.GetView(mover);
            Assert.Equal(hint.Value.IsFlip ? 0 : before.Board[hint.Value.To], after.LastCaptured);
        }
        int game = room.GetView("a").GameNumber;
        if (!room.IsFinished) room.Resign("a");
        room.Rematch("a");
        Assert.Equal(game + 1, room.GetView("a").GameNumber);
        Assert.Equal(0, room.GetView("a").LastCaptured);
    }

    [Fact]
    public void TwoPlayersTakeTurns_AndNobodyIsSentAFaceDownPiece()
    {
        using var room = new DcRoom("TEST1", new DcRoomSettings { TurnSeconds = 0 });
        room.Connect("a", "Ann");
        room.Connect("b", "Ben");
        Assert.False(room.Start("b"));   // not the host
        Assert.True(room.Start("a"));

        string first = room.GetView("a").MyTurn ? "a" : "b", second = first == "a" ? "b" : "a";
        Assert.All(room.GetView(first).Board, p => Assert.Equal(DcRules.Hidden, p));
        Assert.False(room.Play(second, DcMove.Flip(0)));
        Assert.True(room.Play(first, DcMove.Flip(0)));
        foreach (var id in new[] { "a", "b", "someone watching" })
        {
            var view = room.GetView(id);
            Assert.Equal(31, view.Board.Count(p => p == DcRules.Hidden));
            Assert.Equal(id == second, view.MyTurn);
            if (id != second) Assert.Empty(view.Moves);
        }
        Assert.Null(room.Hint(first));
        Assert.NotNull(room.Hint(second));

        Assert.True(room.Resign(second));
        Assert.True(room.IsFinished);
        Assert.Equal(room.GetView(first).MyPlayer, room.GetView(first).Winner);

        // A rematch swaps who goes first.
        Assert.True(room.Rematch(first));
        Assert.True(room.GetView(second).MyTurn);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void QuickPlayStartsAtOnce_WithTheChosenPlayerFirst(bool playerFirst)
    {
        using var room = new DcRoom("TEST2", new DcRoomSettings { QuickPlay = true, TurnSeconds = 0, PlayerFirst = playerFirst });
        room.Connect("a", "Ann");
        var view = room.GetView("a");
        Assert.True(view.Started);
        Assert.Equal(playerFirst ? 0 : 1, view.MyPlayer);
        Assert.Equal(playerFirst, view.MyTurn);
    }
}
