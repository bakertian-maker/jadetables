using GameWeb.Games.Jungle;

namespace GameWeb.Tests;

public class JungleRulesTests
{
    static JgGame Game(string rows, JgSide toMove = JgSide.Red) => new(JgRules.Parse(rows), toMove);
    static JgMove Move(string text) => new(JgGame.Parse(text[..2]), JgGame.Parse(text[2..]));
    static bool Can(JgGame g, string move) => g.LegalMoves().Contains(Move(move));

    [Fact]
    public void TheStart_HasEightAnimalsEach_TheSameWayRound()
    {
        var b = JgRules.StartBoard();
        Assert.Equal(63, b.Length);
        for (int i = 0; i < b.Length; i++) Assert.Equal(b[i], -b[62 - i]);
        Assert.Equal(Enumerable.Range(1, 8), b.Where(p => p > 0).Select(p => (int)p).Order());
        Assert.Equal((sbyte)JgAnimal.Elephant, b[JgGame.Parse("a3")]);
        Assert.Equal((sbyte)JgAnimal.Lion, b[JgGame.Parse("g1")]);
        Assert.Equal(12, JgRules.Water.Count(w => w));
        Assert.Equal(6, JgRules.TrapOf.Count(t => t != 0));
        Assert.True(JgRules.Water[JgGame.Parse("b4")] && JgRules.Water[JgGame.Parse("f6")]);
        Assert.False(JgRules.Water[JgGame.Parse("d5")]);
    }

    [Theory]
    [InlineData('l', 'T', true)]
    [InlineData('t', 'L', false)]
    [InlineData('w', 'W', true)]
    [InlineData('r', 'E', true)]
    [InlineData('e', 'R', false)]
    [InlineData('r', 'C', false)]
    [InlineData('c', 'R', true)]
    [InlineData('w', 'D', true)]
    [InlineData('d', 'W', false)]
    public void HigherOrEqualRankTakes_ExceptRatAndElephant(char attacker, char defender, bool takes) =>
        Assert.Equal(takes, Can(Game($"L....../......./{attacker}{defender}...../......./......./......./......./......./......l"), "a7b7"));

    [Fact]
    public void OnlyTheRatSwims_AndItCantAttackAcrossTheBank()
    {
        var g = Game("L....../......./......./......./......./E....../r.w..../......./.......");
        Assert.False(Can(g, "c3c4"));
        Assert.True(Can(g, "a3a4"));    // rat takes elephant on land
        Assert.True(Can(Game("L....../......./......./......./......./......./.r...../......./......."), "b3b4"));
        Assert.False(Can(Game("L....../......./......./......./......./Er...../......./......./......."), "b4a4"));   // out of the water
        Assert.False(Can(Game("L....../......./......./......./......./rR...../......./......./......."), "a4b4"));   // into the water
        Assert.True(Can(Game("L....../......./......./......./......./.rR..../......./......./......."), "b4c4"));    // both swimming
    }

    [Fact]
    public void LionAndTigerJumpTheRiver_UnlessARatIsInTheWay()
    {
        var g = Game("....L../......./.W...../......./......./......./.l...t./......./.......");
        Assert.True(Can(g, "b3b7"));    // jumps and takes
        Assert.True(Can(g, "f3f7"));
        Assert.True(Can(Game("L....../......./......./......./l....../......./......./......./......."), "a5d5"));
        Assert.False(Can(Game("L....../......./......./......./l.r..../......./......./......./......."), "a5d5"));
        Assert.False(Can(Game("L....../......./.E...../......./......./......./.l...../......./......."), "b3b7"));
        Assert.False(Can(Game("L....../......./......./......./......./......./.p...../......./......."), "b3b7"));
    }

    [Fact]
    public void APieceInTheEnemysTrap_CanBeTakenByAnything()
    {
        Assert.True(Can(Game("L....../......./......./......./......./......./......./...E.../..r...."), "c1c2"));
        Assert.True(Can(Game("L....../......./......./......./......./......./...r.../...E.../......."), "d3d2"));
        Assert.True(Can(Game("L....../......./......./......./......./......./...c.../...E.../......."), "d3d2"));
        // Its own trap doesn't weaken a piece.
        Assert.False(Can(Game("L....../...E.../...c.../......./......./......./......./......./......."), "d7d8"));
    }

    [Fact]
    public void WalkingIntoTheEnemyDenWins_AndYourOwnIsClosed()
    {
        var g = Game("..c..../......./......./......./......./......./......./......./..l...E");
        Assert.False(Can(g, "c1d1"));
        Assert.True(g.Play(JgSide.Red, Move("c9d9")));
        Assert.Equal((JgSide.Red, JgEnd.Den), (g.Winner, g.End));
        Assert.Empty(g.LegalMoves());
    }

    [Fact]
    public void TakingTheLastPiece_OrLeavingNoMove_Wins()
    {
        var g = Game("lC...../......./......./......./......./......./......./......./.......");
        Assert.True(g.Play(JgSide.Red, Move("a9b9")));
        Assert.Equal((JgSide.Red, JgEnd.AllCaptured), (g.Winner, g.End));

        var stuck = Game("Cl...../......./l....../......./......./......./......./......./.......");
        Assert.True(stuck.Play(JgSide.Red, Move("a7a8")));
        Assert.Equal((JgSide.Red, JgEnd.NoMoves), (stuck.Winner, stuck.End));
    }

    [Fact]
    public void TheThirdRepetition_AndAQuietStretch_AreDraws()
    {
        var g = new JgGame();
        string[] round = ["a1b1", "g9f9", "b1a1", "f9g9"];
        for (int i = 0; i < 8; i++) Assert.True(g.Play(g.ToMove, Move(round[i % 4])));
        Assert.Equal((null, JgEnd.Repetition), (g.Winner, g.End));

        // Two pieces walking round loops of different lengths don't repeat before the limit.
        var quiet = Game("......./.L...../......./......./......./......./......./.....l./.......");
        var rng = new Random(5);
        while (!quiet.IsOver)
        {
            var fresh = quiet.LegalMoves().Where(m => JgRules.TrapOf[m.To] == 0 && m.To != JgRules.DenOf(1) && m.To != JgRules.DenOf(-1)
                && (quiet.ToMove == JgSide.Red ? JgRules.Row(m.To) >= 6 : JgRules.Row(m.To) <= 2)).ToList();
            quiet.Play(quiet.ToMove, fresh.MinBy(m => (SeenAfter(quiet, m), rng.Next())));
        }
        Assert.Equal(JgEnd.NoProgress, quiet.End);
        Assert.Equal(JgGame.NoProgressLimit, quiet.MoveCount);
    }

    static int SeenAfter(JgGame g, JgMove m)
    {
        var b = g.Board.ToArray();
        b[m.To] = b[m.From];
        b[m.From] = 0;
        return g.TimesSeen(JgRules.Hash(b, -JgRules.Sign(g.ToMove)));
    }

    [Fact]
    public void ResigningGivesTheOtherSideTheGame()
    {
        var g = new JgGame();
        Assert.False(g.Play(JgSide.Blue, Move("g9f9")));   // not Blue's turn
        Assert.True(g.Resign(JgSide.Blue));
        Assert.Equal((JgSide.Red, JgEnd.Resigned), (g.Winner, g.End));
        Assert.False(g.Resign(JgSide.Red));
    }
}

public class JungleBotTests
{
    [Theory]
    [InlineData(JgLevel.Beginner)]
    [InlineData(JgLevel.Medium)]
    [InlineData(JgLevel.Difficult)]
    public void WholeGamesAreLegal_AndLeaveTheBoardAlone(JgLevel level)
    {
        for (int seed = 0; seed < (level == JgLevel.Difficult ? 1 : 10); seed++)
        {
            var g = new JgGame();
            var rng = new Random(seed);
            while (!g.IsOver)
            {
                var before = g.Board.ToArray();
                var m = JgBot.ChooseMove(g, level, rng);
                Assert.Equal(before, g.Board.ToArray());
                Assert.True(g.Play(g.ToMove, m));
            }
        }
    }

    [Theory]
    [InlineData(JgLevel.Beginner)]
    [InlineData(JgLevel.Medium)]
    [InlineData(JgLevel.Difficult)]
    public void WalksIntoAnOpenDen(JgLevel level)
    {
        for (int seed = 0; seed < 10; seed++)
        {
            var g = new JgGame(JgRules.Parse("..c..../......./......E/......./......./......./......./......./l......"), JgSide.Red);
            Assert.Equal(new JgMove(JgGame.Parse("c9"), JgGame.Parse("d9")), JgBot.ChooseMove(g, level, new Random(seed)));
        }
    }

    [Theory]
    [InlineData(JgLevel.Medium)]
    [InlineData(JgLevel.Difficult)]
    public void StopsAPieceAboutToEnterTheDen(JgLevel level)
    {
        // Blue's lion stands in Red's trap: the cat must take it.
        for (int seed = 0; seed < 10; seed++)
        {
            var g = new JgGame(JgRules.Parse("......./......./......E/......./......./......./...c.../...L.../t......"), JgSide.Red);
            Assert.Equal(new JgMove(JgGame.Parse("d3"), JgGame.Parse("d2")), JgBot.ChooseMove(g, level, new Random(seed)));
        }
    }
}

public class JungleRoomTests
{
    [Fact]
    public void TheHintStaysTheSame_AndAMoveSaysWhatItCaptured()
    {
        using var room = new JgRoom("TEST3", new JgRoomSettings { TurnSeconds = 0 });
        room.Connect("a", "Ann");
        room.Connect("b", "Ben");
        room.Start("a");
        for (int i = 0; i < 2; i++)
        {
            string mover = room.GetView("a").MyTurn ? "a" : "b";
            var hint = room.Hint(mover);
            Assert.NotNull(hint);
            Assert.Equal(hint, room.Hint(mover));
            Assert.True(room.Play(mover, hint.Value));
        }
        // Then anything goes, taking whatever can be taken. A game may end early: play again.
        int captured = 0;
        var rng = new Random(1);
        for (int i = 0; i < 5000 && captured < 5; i++)
        {
            if (room.IsFinished)
            {
                Assert.True(room.Rematch("a"));
                captured = 0;
            }
            string mover = room.GetView("a").MyTurn ? "a" : "b";
            var before = room.GetView(mover);
            var moves = before.Moves.SelectMany(m => m.Value.Select(to => new JgMove(m.Key, to))).ToArray();
            rng.Shuffle(moves);
            var move = moves.MaxBy(m => Math.Abs(before.Board[m.To]));
            Assert.True(room.Play(mover, move));
            Assert.Equal(before.Board[move.To], room.GetView(mover).LastCaptured);
            if (before.Board[move.To] != 0) captured++;
        }
        Assert.Equal(5, captured);
        Assert.Equal(captured, room.GetView("a").Captured.Count);
        int game = room.GetView("a").GameNumber;
        if (!room.IsFinished) room.Resign("a");
        room.Rematch("a");
        Assert.Equal(game + 1, room.GetView("a").GameNumber);
    }

    [Fact]
    public void TwoPlayersTakeTurns_AndARematchSwapsSides()
    {
        using var room = new JgRoom("TEST1", new JgRoomSettings { TurnSeconds = 0 });
        room.Connect("a", "Ann");
        room.Connect("b", "Ben");
        Assert.False(room.Start("b"));   // not the host
        Assert.True(room.Start("a"));

        string red = room.GetView("a").MySide == JgSide.Red ? "a" : "b", blue = red == "a" ? "b" : "a";
        Assert.True(room.GetView(red).MyTurn);
        Assert.Empty(room.GetView(blue).Moves);
        Assert.False(room.Play(blue, new JgMove(JgGame.Parse("g9"), JgGame.Parse("f9"))));
        Assert.True(room.Play(red, new JgMove(JgGame.Parse("a1"), JgGame.Parse("b1"))));
        Assert.Null(room.Hint(red));
        Assert.NotNull(room.Hint(blue));
        Assert.Null(room.GetView("someone watching").MySide);

        Assert.True(room.Resign(blue));
        Assert.Equal(JgSide.Red, room.GetView(red).Winner);
        Assert.True(room.Rematch(red));
        Assert.Equal(JgSide.Red, room.GetView(blue).MySide);
    }

    [Theory]
    [InlineData(JgSide.Red)]
    [InlineData(JgSide.Blue)]
    public void QuickPlayStartsAtOnce_OnTheChosenSide(JgSide side)
    {
        using var room = new JgRoom("TEST2", new JgRoomSettings { QuickPlay = true, TurnSeconds = 0, PlayerSide = side });
        room.Connect("a", "Ann");
        Assert.True(room.GetView("a").Started);
        Assert.Equal(side, room.GetView("a").MySide);
    }
}
