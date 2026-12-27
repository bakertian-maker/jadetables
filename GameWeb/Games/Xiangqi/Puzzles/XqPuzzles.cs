namespace GameWeb.Games.Xiangqi.Puzzles;

public enum XqPuzzleLevel { Easy, Medium, Hard }

/// <param name="Line">Red's move, Black's reply, and so on, ending with Red's checkmate.</param>
public sealed record XqPuzzle(XqPuzzleLevel Level, string Fen, IReadOnlyList<XqMove> Line)
{
    /// <summary>Red moves needed.</summary>
    public int Moves => (Line.Count + 1) / 2;
}

/// <summary>The puzzle collection and which ones belong to a day. Days change at midnight UTC, everywhere at once.</summary>
public static class XqPuzzles
{
    static readonly DateOnly FirstDay = new(2026, 12, 27);

    static readonly Lazy<IReadOnlyList<XqPuzzle>[]> Loaded = new(Load);

    public static IReadOnlyList<XqPuzzle> Of(XqPuzzleLevel level) => Loaded.Value[(int)level];

    /// <summary>Puzzle day 1 is 27 December 2026.</summary>
    public static int DayNumber(DateTime utc) => Math.Max(1, DateOnly.FromDateTime(utc).DayNumber - FirstDay.DayNumber + 1);

    public static DateOnly DateOf(int day) => FirstDay.AddDays(day - 1);

    /// <summary>When a level runs out, it starts again from the beginning.</summary>
    public static XqPuzzle For(int day, XqPuzzleLevel level)
    {
        var list = Of(level);
        return list[(day - 1) % list.Count];
    }

    static IReadOnlyList<XqPuzzle>[] Load()
    {
        using var stream = typeof(XqPuzzles).Assembly.GetManifestResourceStream("XiangqiPuzzles")
            ?? throw new InvalidOperationException("The Xiangqi puzzle collection is missing from the build.");
        using var reader = new StreamReader(stream);
        var levels = Enum.GetValues<XqPuzzleLevel>().Select(_ => new List<XqPuzzle>()).ToArray();
        while (reader.ReadLine() is { } line)
        {
            if (line.Length == 0 || line[0] == '#') continue;
            var parts = line.Split('|');
            var level = Enum.Parse<XqPuzzleLevel>(parts[0]);
            levels[(int)level].Add(new XqPuzzle(level, parts[1], parts[2].Split(' ').Select(XqMove.Parse).ToList()));
        }
        return levels;
    }
}
