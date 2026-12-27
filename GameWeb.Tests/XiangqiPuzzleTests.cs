using GameWeb.Games.Xiangqi;
using GameWeb.Games.Xiangqi.Puzzles;

namespace GameWeb.Tests;

public class XiangqiPuzzleTests
{
    static readonly XqPuzzle[] All = [.. Enum.GetValues<XqPuzzleLevel>().SelectMany(XqPuzzles.Of)];

    /// <summary>A plain search written separately from the solver, so a mistake there can't hide.</summary>
    static bool ForcesMate(XqPosition pos, int moves)
    {
        if (moves == 0) return false;
        foreach (var m in pos.LegalMoves())
        {
            var next = pos.Clone();
            next.Make(m);
            if (ChecksAndHolds(next, moves)) return true;
        }
        return false;
    }

    static bool ChecksAndHolds(XqPosition next, int moves)
    {
        if (!next.InCheck(next.SideToMove)) return false;
        var replies = next.LegalMoves();
        return replies.Count == 0 || (moves > 1 && replies.All(r =>
        {
            var after = next.Clone();
            after.Make(r);
            return ForcesMate(after, moves - 1);
        }));
    }

    [Fact]
    public void EveryLevelHasPlentyOfPuzzles_AndNoneIsRepeated()
    {
        foreach (var level in Enum.GetValues<XqPuzzleLevel>())
        {
            var list = XqPuzzles.Of(level);
            Assert.True(list.Count >= 100, $"{level}: {list.Count}");
            Assert.All(list, p => Assert.InRange(p.Moves, level == XqPuzzleLevel.Easy ? 1 : level == XqPuzzleLevel.Medium ? 3 : 4,
                level == XqPuzzleLevel.Easy ? 2 : level == XqPuzzleLevel.Medium ? 3 : 5));
        }
        Assert.Equal(All.Length, All.Select(p => p.Fen).Distinct().Count());
    }

    [Fact]
    public void EveryPuzzle_StartsFromAProperPosition()
    {
        Assert.All(All, p =>
        {
            var pos = XqPosition.FromFen(p.Fen);
            Assert.Equal(XqSide.Red, pos.SideToMove);
            Assert.False(pos.InCheck(XqSide.Red));
            Assert.False(pos.InCheck(XqSide.Black));
            var board = pos.BoardCopy();
            Assert.Equal(1, board.Count(x => x == Pieces.General));
            Assert.Equal(1, board.Count(x => x == -Pieces.General));
            foreach (int side in new[] { 1, -1 })
            {
                foreach (int type in new[] { Pieces.Advisor, Pieces.Elephant, Pieces.Horse, Pieces.Chariot, Pieces.Cannon })
                    Assert.True(board.Count(x => x == side * type) <= 2);
                Assert.True(board.Count(x => x == side * Pieces.Soldier) <= 5);
            }
        });
    }

    [Fact]
    public void EveryPuzzle_HasExactlyOneSolution_ThatCantBeShortened()
    {
        Parallel.ForEach(All, p =>
        {
            var game = new XqGame(p.Fen);
            for (int i = 0; i < p.Line.Count; i++)
            {
                if (i % 2 == 0)
                {
                    int left = p.Moves - i / 2;
                    Assert.False(ForcesMate(game.Position, left - 1), $"shorter: {p.Fen}");
                    var winning = game.LegalMoves().Where(m =>
                    {
                        var next = game.Position.Clone();
                        next.Make(m);
                        return ChecksAndHolds(next, left);
                    }).ToList();
                    Assert.Contains(p.Line[i], winning);
                    if (left > 1) Assert.True(winning.Count == 1, $"two answers: {p.Fen}");
                }
                Assert.True(game.TryMove(p.Line[i]), $"illegal move {p.Line[i]}: {p.Fen}");
            }
            Assert.Equal(XqResult.RedWins, game.Result);
            Assert.Equal(XqEndReason.Checkmate, game.Reason);
        });
    }

    [Fact]
    public void Session_RefusesWrongMoves_AndPlaysThroughToMate()
    {
        foreach (var p in All)
        {
            var s = new XqPuzzleSession(p);
            Assert.Equal(p.Moves, s.MovesLeft);
            while (!s.Solved)
            {
                int before = s.Game.History.Count;
                if (s.MovesLeft > 1)
                {
                    foreach (var wrong in s.Game.LegalMoves().Where(m => m != s.Next).ToList())
                        Assert.Contains(s.Try(wrong), new[] { XqPuzzleAnswer.Wrong, XqPuzzleAnswer.NotCheck });
                    Assert.Equal(before, s.Game.History.Count);
                    Assert.Equal(XqPuzzleAnswer.Right, s.Try(s.Next!.Value));
                    Assert.Equal(XqPuzzleAnswer.NotNow, s.Try(p.Line[0]));   // Black's turn
                    s.PlayReply();
                }
                else Assert.Equal(XqPuzzleAnswer.Solved, s.Try(s.Next!.Value));
            }
            Assert.Equal(0, s.MovesLeft);
            Assert.Null(s.Next);
        }
    }

    [Fact]
    public void Days_ChangeAtMidnightUtc_AndTheCollectionStartsAgain()
    {
        Assert.Equal(1, XqPuzzles.DayNumber(new DateTime(2026, 12, 27, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(1, XqPuzzles.DayNumber(new DateTime(2026, 12, 27, 23, 59, 59, DateTimeKind.Utc)));
        Assert.Equal(2, XqPuzzles.DayNumber(new DateTime(2026, 12, 28, 0, 0, 0, DateTimeKind.Utc)));
        Assert.Equal(1, XqPuzzles.DayNumber(new DateTime(2020, 1, 1)));
        Assert.Equal(new DateOnly(2026, 12, 28), XqPuzzles.DateOf(2));
        int count = XqPuzzles.Of(XqPuzzleLevel.Hard).Count;
        Assert.NotEqual(XqPuzzles.For(1, XqPuzzleLevel.Hard), XqPuzzles.For(2, XqPuzzleLevel.Hard));
        Assert.Equal(XqPuzzles.For(1, XqPuzzleLevel.Hard), XqPuzzles.For(1 + count, XqPuzzleLevel.Hard));
    }

    [Fact]
    public void Streak_GrowsOncePerDay_AndEndsAfterAMissedDay()
    {
        var p = new XqPuzzleProgress().Solve(5, XqPuzzleLevel.Easy);
        Assert.Equal((1, 1, 1), (p.Streak, p.Best, p.Total));
        Assert.Same(p, p.Solve(5, XqPuzzleLevel.Easy));
        p = p.Solve(5, XqPuzzleLevel.Hard);
        Assert.Equal((1, 2), (p.Streak, p.Total));
        Assert.True(p.IsSolved(5, XqPuzzleLevel.Hard));
        Assert.False(p.IsSolved(5, XqPuzzleLevel.Medium));

        p = p.Solve(6, XqPuzzleLevel.Medium);
        Assert.Equal(2, p.Streak);
        Assert.False(p.IsSolved(6, XqPuzzleLevel.Easy));
        Assert.Equal(2, p.StreakOn(7));
        Assert.Equal(0, p.StreakOn(8));
        Assert.Same(p, p.Solve(5, XqPuzzleLevel.Medium));   // a page left open since yesterday

        p = p.Solve(9, XqPuzzleLevel.Easy);
        Assert.Equal((1, 2, 4), (p.Streak, p.Best, p.Total));
        Assert.Equal(p, XqPuzzleProgress.Parse(p.ToJson(), 9));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("nonsense")]
    [InlineData("null")]
    [InlineData("{\"Day\":99,\"Streak\":50}")]
    [InlineData("{\"Day\":2,\"Streak\":-4}")]
    public void UnusableStoredProgress_StartsAfresh(string? stored) =>
        Assert.Equal(new XqPuzzleProgress(), XqPuzzleProgress.Parse(stored, 10));
}
