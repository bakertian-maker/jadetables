using GameWeb.Data;
using GameWeb.Games.Archive;
using GameWeb.Games.Checkers;

namespace GameWeb.Tests;

public class CheckersRulesTests
{
    static int At(int x, int z) => Enumerable.Range(0, CcBoard.Cells).Single(c => CcBoard.Holes[c].X == x && CcBoard.Holes[c].Z == z);

    static CcGame Game(int players, int toMove, params (int Cell, int Player)[] marbles)
    {
        var board = new sbyte[CcBoard.Cells];
        foreach (var (cell, player) in marbles) board[cell] = (sbyte)(player + 1);
        return new CcGame(players, board, toMove);
    }

    static IEnumerable<int> Fill(int point) => CcBoard.PointCells[point];

    [Fact]
    public void TheStarHas121Holes_SixPointsOfTen_AndTurnsOntoItself()
    {
        Assert.Equal(121, CcBoard.Holes.Length);
        Assert.All(CcBoard.PointCells, p => Assert.Equal(10, p.Length));
        for (int c = 0; c < CcBoard.Cells; c++)
        {
            Assert.Equal(c, CcBoard.Turn(c, 6));
            int p = CcBoard.PointOf[c];
            Assert.Equal(p < 0 ? -1 : (p + 1) % 6, CcBoard.PointOf[CcBoard.Turn(c, 1)]);
            for (int d = 0; d < 6; d++)
                if (CcBoard.Next[c][d] is >= 0 and var n) Assert.Equal(c, CcBoard.Next[n][d ^ 1]);
        }
        Assert.All(Enumerable.Range(0, 6), p => Assert.Equal(20, Fill(CcBoard.Opposite(p)).Sum(c => CcBoard.ToTip[p][c])));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    public void EveryoneStartsWithTenMarbles_AndFourteenOpeningMoves(int players)
    {
        var g = new CcGame(players);
        for (int p = 0; p < players; p++) Assert.Equal(10, g.Board.ToArray().Count(b => b == p + 1));
        Assert.Equal(14, g.LegalMoves().Count);   // 8 steps from the front row, 6 jumps from the row behind
        Assert.True(g.Play(0, g.LegalMoves()[0]));
        Assert.Equal(1, g.ToMove);
        Assert.False(g.Play(0, new CcMove(0, 1)));
    }

    [Fact]
    public void AMarbleSteps_OrJumpsAsOftenAsItCan_ButNotBoth()
    {
        // Jump along z = 0 over (1), then (3), with a marble of each colour in the way.
        var g = Game(2, 0, (At(-2, 0), 0), (At(-1, 0), 1), (At(1, 0), 0), (At(4, -4), 1));
        var to = g.Destinations(At(-2, 0));
        Assert.Contains(At(0, 0), to);
        Assert.Contains(At(2, 0), to);
        Assert.DoesNotContain(At(3, 0), to);    // no step after a jump
        Assert.Equal(5 + 2, to.Count);          // five free neighbours and two landings
        Assert.True(g.Play(0, new CcMove(At(-2, 0), At(2, 0))));
        Assert.Equal([At(-2, 0), At(0, 0), At(2, 0)], g.LastPath);
        Assert.Equal(2, g.Board[At(-1, 0)]);    // nothing is captured
    }

    [Fact]
    public void TwoMarblesInARow_OrAGap_CantBeJumped()
    {
        var g = Game(2, 0, (At(-2, 0), 0), (At(-1, 0), 1), (At(0, 0), 1), (At(-2, 2), 1));
        Assert.DoesNotContain(At(1, 0), g.Destinations(At(-2, 0)));
        Assert.DoesNotContain(At(-2, 3), g.Destinations(At(-2, 0)));
    }

    [Fact]
    public void AMarbleMayJumpThroughAnotherPoint_ButNotStopThere_AndStaysOnceHome()
    {
        // Player 0 is from the bottom (point 0), so points 1, 2, 4 and 5 are other people's.
        int inside = CcBoard.PointCells[4].First(c => CcBoard.Next[c].Any(n => n >= 0 && CcBoard.PointOf[n] < 0));
        int edge = CcBoard.Next[inside].First(n => n >= 0 && CcBoard.PointOf[n] < 0);
        Assert.DoesNotContain(inside, Game(2, 0, (edge, 0)).Destinations(edge));

        int home = CcBoard.PointCells[3][^1];   // in the front row of the far point
        Assert.All(Game(2, 0, (home, 0)).Destinations(home), c => Assert.Equal(3, CcBoard.PointOf[c]));
    }

    [Fact]
    public void FillingTheFarPointWins_EvenIfAnEnemyMarbleNeverLeft()
    {
        var far = Fill(3).ToArray();
        int gap = far[^1], beside = CcBoard.Next[gap].First(n => n >= 0 && CcBoard.PointOf[n] < 0);
        var marbles = far[1..^1].Select(c => (c, 0)).Append((far[0], 1)).Append((beside, 0)).Append((At(0, 0), 1)).ToArray();
        var g = Game(2, 0, marbles);
        Assert.True(g.Play(0, new CcMove(beside, gap)));
        Assert.Equal((0, CcEnd.Home), (g.Winner, g.End));
        Assert.Equal(0, g.Scores()[0]);
        Assert.True(g.Scores()[1] < 0);
        Assert.Empty(g.LegalMoves());
    }

    [Fact]
    public void APlayerWithNoMove_MissesTheTurn()
    {
        // Player 1's only marble sits in its far tip behind a full double row, so it can't move.
        var tip = CcBoard.PointCells[0].Single(c => CcBoard.ToTip[3][c] == 0);
        var wall = CcBoard.PointCells[0].Where(c => CcBoard.ToTip[3][c] is 1 or 2).Select(c => (c, 0));
        var g = Game(2, 0, [(tip, 1), (At(0, 0), 0), .. wall]);
        Assert.True(g.Play(0, new CcMove(At(0, 0), At(1, 0))));
        Assert.Equal(0, g.ToMove);
    }

    [Fact]
    public void ResigningIsForTwoPlayers()
    {
        var two = new CcGame(2);
        Assert.True(two.Resign(0));
        Assert.Equal((1, CcEnd.Resigned), (two.Winner, two.End));
        Assert.False(new CcGame(3).Resign(0));
    }
}

public class CheckersBotTests
{
    [Theory]
    [InlineData(2, CcLevel.Beginner)]
    [InlineData(3, CcLevel.Beginner)]
    [InlineData(4, CcLevel.Medium)]
    [InlineData(6, CcLevel.Medium)]
    [InlineData(2, CcLevel.Difficult)]
    [InlineData(6, CcLevel.Difficult)]
    public void WholeGamesAreLegal_AndSomebodyGetsHome(int players, CcLevel level)
    {
        for (int seed = 0; seed < (level == CcLevel.Difficult ? 1 : 3); seed++)
        {
            var g = new CcGame(players);
            var rng = new Random(seed);
            while (!g.IsOver)
            {
                var before = g.Board.ToArray();
                var m = CcBot.ChooseMove(g, level, rng);
                Assert.Equal(before, g.Board.ToArray());
                Assert.True(g.Play(g.ToMove, m));
            }
            Assert.Equal(CcEnd.Home, g.End);
        }
    }
}

public class CheckersRoomTests
{
    sealed class Saved : IGameArchive
    {
        public List<FinishedGame> Games { get; } = [];
        public void Save(FinishedGame game) => Games.Add(game);
    }

    static GameRecord Record(FinishedGame g) => new()
    {
        GameType = g.Type, Result = g.Result, Reason = g.Reason, PlyCount = (short)g.PlyCount,
        Players = [.. g.Players.Select(p => new GamePlayerRecord
        {
            Seat = (byte)p.Seat, Side = p.Side, PlayerKey = p.PlayerId is null ? null : [(byte)p.PlayerId[0]],
            IsBot = p.IsBot, BotLevel = p.BotLevel, Score = p.Score,
        })],
    };

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(6)]
    public void EverySeatGetsAPoint_AndOnlyThePlayerToMoveSeesMoves(int players)
    {
        using var room = new CcRoom("TEST1", new CcRoomSettings { Players = players, TurnSeconds = 0 });
        var ids = Enumerable.Range(0, players).Select(i => ((char)('a' + i)).ToString()).ToArray();
        foreach (var id in ids) room.Connect(id, "P" + id);
        Assert.Equal(GameWeb.Games.Rooms.JoinOutcome.Full, room.Connect("z", "Late"));
        Assert.True(room.Start("a"));

        var views = ids.Select(room.GetView).ToArray();
        Assert.Equal(Enumerable.Range(0, players), views.Select(v => v.Me!.Value).Order());
        var mover = Assert.Single(views, v => v.MyTurn);
        Assert.Equal(0, mover.Me);
        Assert.NotEmpty(mover.Moves);
        Assert.All(views.Where(v => !v.MyTurn), v => Assert.Empty(v.Moves));

        string first = ids[Array.IndexOf(views, mover)], second = ids[(Array.IndexOf(ids, first) + 1) % players];
        Assert.False(room.Play(second, new CcMove(0, 1)));
        var from = mover.Moves.First();
        Assert.True(room.Play(first, new CcMove(from.Key, from.Value[0])));
        Assert.True(room.GetView(second).MyTurn);
        Assert.NotNull(room.Hint(second));
        Assert.Equal(players == 2, room.Resign(first));
    }

    [Fact]
    public void TheComputerWaitsForALongRunOfJumpsToLand()
    {
        var now = DateTime.UtcNow;
        using var room = new CcRoom("TEST4", new CcRoomSettings { TurnSeconds = 0, QuickPlay = true }) { Clock = () => now };
        room.Connect("a", "Ann");
        int longest = 0;
        for (int turn = 0; turn < 60 && !room.IsFinished && longest < 5; turn++)
        {
            if (!room.GetView("a").MyTurn)
            {
                now += TimeSpan.FromSeconds(5);
                room.TickNow();
                continue;
            }
            var hint = room.Hint("a");
            Assert.Equal(hint, room.Hint("a"));
            Assert.True(room.Play("a", hint!.Value));
            int holes = room.GetView("a").LastPath.Count, moves = room.GetView("a").MoveCount;
            if (holes < 5 || room.IsFinished) continue;
            longest = holes;
            room.TickNow();
            now += TimeSpan.FromMilliseconds(950);
            room.TickNow();
            Assert.Equal(moves, room.GetView("a").MoveCount);
            now += TimeSpan.FromMilliseconds(190 * holes);
            room.TickNow();
            Assert.Equal(moves + 1, room.GetView("a").MoveCount);
        }
        Assert.True(longest >= 5);
    }

    [Fact]
    public void ATwoPlayerGame_IsSavedAsAWinAndALoss()
    {
        var saved = new Saved();
        using var room = new CcRoom("TEST2", new CcRoomSettings { TurnSeconds = 0 }) { Archive = saved };
        room.Connect("a", "Ann");
        room.Connect("b", "Ben");
        room.Start("a");
        Assert.True(room.Resign("a"));
        var record = Record(Assert.Single(saved.Games));
        Assert.Equal(GameOutcome.Loss, AccountStore.Describe(record, new HashSet<string> { Convert.ToHexString([(byte)'a']) })!.Outcome);
        Assert.Equal(GameOutcome.Win, AccountStore.Describe(record, new HashSet<string> { Convert.ToHexString([(byte)'b']) })!.Outcome);
        Assert.True(room.Rematch("b"));
    }

    [Fact]
    public void ABiggerGame_IsSavedWithPlaces()
    {
        var saved = new Saved();
        var now = DateTime.UtcNow;
        using var room = new CcRoom("TEST3", new CcRoomSettings { Players = 3, TurnSeconds = 1, QuickPlay = true, BotLevel = CcLevel.Beginner }) { Archive = saved, Clock = () => now };
        room.Connect("a", "Ann");
        for (int i = 0; i < 5000 && !room.IsFinished; i++)
        {
            now += TimeSpan.FromSeconds(2);   // Ann never moves, so the computer moves for her when time runs out
            room.TickNow();
        }
        var game = Assert.Single(saved.Games);
        Assert.Equal(0, game.Result);
        Assert.Single(game.Players, p => p.Score == 0);
        var entry = AccountStore.Describe(Record(game), new HashSet<string> { Convert.ToHexString([(byte)'a']) })!;
        Assert.InRange(entry.Place!.Value, 1, 3);
        Assert.Equal(room.GetView("a").Players[room.GetView("a").Me!.Value].Place, entry.Place);
    }
}
