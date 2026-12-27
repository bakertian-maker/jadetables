using System.Text.Json;

namespace GameWeb.Games.Xiangqi.Puzzles;

public enum XqPuzzleAnswer { NotNow, NotCheck, Wrong, Right, Solved }

/// <summary>One attempt at a puzzle: checks the player's moves against the solution and plays Black's replies.</summary>
public sealed class XqPuzzleSession(XqPuzzle puzzle)
{
    public XqPuzzle Puzzle { get; } = puzzle;
    public XqGame Game { get; } = new(puzzle.Fen);

    public bool Solved => Game.Result == XqResult.RedWins;
    public bool PlayerToMove => !Game.IsOver && Game.SideToMove == XqSide.Red;
    /// <summary>Red moves still needed.</summary>
    public int MovesLeft => Puzzle.Moves - (Game.History.Count + 1) / 2;
    /// <summary>The right move now, while it is the player's turn.</summary>
    public XqMove? Next => PlayerToMove && Game.History.Count < Puzzle.Line.Count ? Puzzle.Line[Game.History.Count] : null;

    /// <summary>Plays the move if it is right; a wrong one leaves the board as it is.</summary>
    public XqPuzzleAnswer Try(XqMove move)
    {
        if (!PlayerToMove || !Game.LegalMoves().Contains(move)) return XqPuzzleAnswer.NotNow;
        var after = Game.Position.Clone();
        after.Make(move);
        // Any checkmate will do; before that, only the solution's move forces one in time.
        bool wins = after.LegalMoves().Count == 0;
        if (!wins && move != Next)
            return after.InCheck(XqSide.Black) ? XqPuzzleAnswer.Wrong : XqPuzzleAnswer.NotCheck;
        Game.TryMove(move);
        return wins ? XqPuzzleAnswer.Solved : XqPuzzleAnswer.Right;
    }

    public void PlayReply()
    {
        if (!Game.IsOver && Game.SideToMove == XqSide.Black) Game.TryMove(Puzzle.Line[Game.History.Count]);
    }
}

/// <summary>
/// The player's record, kept in their browser only. A day counts towards the streak once any of its
/// puzzles is solved.
/// </summary>
public sealed record XqPuzzleProgress
{
    /// <summary>The last day with a solved puzzle, and which levels were solved that day (one bit each).</summary>
    public int Day { get; init; }
    public int Levels { get; init; }
    public int Streak { get; init; }
    public int Best { get; init; }
    public int Total { get; init; }

    public bool IsSolved(int day, XqPuzzleLevel level) => day == Day && (Levels & (1 << (int)level)) != 0;

    /// <summary>A streak lasts until a whole day passes without a solved puzzle.</summary>
    public int StreakOn(int day) => Day >= day - 1 ? Streak : 0;

    public XqPuzzleProgress Solve(int day, XqPuzzleLevel level)
    {
        // Already counted, or a page left open since before the last one solved.
        if (day < Day || IsSolved(day, level)) return this;
        int streak = day == Day ? Streak : StreakOn(day) + 1;
        return new XqPuzzleProgress
        {
            Day = day,
            Levels = (day == Day ? Levels : 0) | 1 << (int)level,
            Streak = streak,
            Best = Math.Max(Best, streak),
            Total = Total + 1,
        };
    }

    public string ToJson() => JsonSerializer.Serialize(this);

    /// <summary>Reads what the browser stored; anything unreadable, or from the future, starts afresh.</summary>
    public static XqPuzzleProgress Parse(string? json, int today)
    {
        try
        {
            if (!string.IsNullOrEmpty(json) && json.Length < 300
                && JsonSerializer.Deserialize<XqPuzzleProgress>(json) is { Day: >= 0, Streak: >= 0, Best: >= 0, Total: >= 0 } p && p.Day <= today)
                return p;
        }
        catch (JsonException) { }
        return new XqPuzzleProgress();
    }
}
