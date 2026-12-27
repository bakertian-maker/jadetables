using System.Text;

namespace GameWeb.Games.Xiangqi.Puzzles;

/// <summary>
/// Command line: composes the puzzle collection.
/// <code>
/// dotnet run -c Release --project GameWeb -- make-xiangqi-puzzles --out GameWeb/Games/Xiangqi/Puzzles/puzzles.txt [--seconds 60] [--per-level 120] [--threads N] [--seed 1]
/// </code>
/// This replaces the whole file, so every day's puzzle changes. To keep the ones already published, write to
/// another file and add its lines at the end.
/// </summary>
public static class XqPuzzleCommand
{
    public const string Name = "make-xiangqi-puzzles";

    public static int Run(string[] args)
    {
        string? Option(string name) => Array.IndexOf(args, name) is >= 0 and var i && i + 1 < args.Length ? args[i + 1] : null;
        int Number(string name, int fallback) => int.TryParse(Option(name), out var n) ? n : fallback;

        int seconds = Number("--seconds", 60), perLevel = Number("--per-level", 120), seed = Number("--seed", 1);
        int threads = Number("--threads", Math.Max(1, Environment.ProcessorCount - 2));
        var all = XqPuzzleMaker.Compose(TimeSpan.FromSeconds(seconds), threads, seed);
        foreach (var g in all.GroupBy(c => c.Moves).OrderBy(g => g.Key))
            Console.WriteLine($"{g.Key} moves: {g.Count()} found, {g.Select(c => c.Material).Distinct().Count()} kinds of material, best score {g.Max(c => c.Score)}");

        if (Option("--out") is not { } path) return 0;
        var rng = new Random(seed);
        var text = new StringBuilder("# Daily Xiangqi puzzles: level|position|solution. Made and proved by make-xiangqi-puzzles; add new ones at the end.\n");
        void Level(XqPuzzleLevel level, params (int Moves, int Count)[] parts)
        {
            var picked = parts.SelectMany(p => XqPuzzleMaker.Select(all, p.Moves, p.Count)).ToArray();
            rng.Shuffle(picked);
            foreach (var c in picked) text.Append(level).Append('|').Append(c.Fen).Append('|').AppendJoin(' ', c.Line).Append('\n');
            Console.WriteLine($"{level}: {picked.Length}");
        }
        Level(XqPuzzleLevel.Easy, (1, perLevel / 4), (2, perLevel - perLevel / 4));
        Level(XqPuzzleLevel.Medium, (3, perLevel));
        Level(XqPuzzleLevel.Hard, (4, perLevel - perLevel / 3), (5, perLevel / 3));
        File.WriteAllText(path, text.ToString());
        return 0;
    }
}
