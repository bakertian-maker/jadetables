using GameWeb.Games.Mahjong;

namespace GameWeb.Games.MahjongSolitaire;

// Coordinates use half-tile units so the turtle's head, tail and cap can straddle rows.
public readonly record struct TilePosition(int X, int Y, int Layer);
public readonly record struct TilePair(int First, int Second);

/// <param name="Solvable">False: the board can no longer be cleared from here. Null: not known.</param>
public readonly record struct SolitaireHint(TilePair Pair, bool? Solvable);

public sealed class SolitaireGame
{
    /// <summary>One step back: a pair put back, or (a shuffle) the faces as they were.</summary>
    readonly record struct Step(TilePair Pair, int[]? Faces, int Seed, TilePair[] Way);

    readonly int[] dealt;
    readonly TilePair[] dealtWay;
    readonly bool[] present;
    readonly Stack<Step> history = new();
    int[] kinds;
    /// <summary>A known way to clear the board from here, next pair first.</summary>
    TilePair[] way;

    SolitaireGame(SolitaireLayout layout, int seed, int[] kinds, TilePair[] solution)
    {
        (Layout, Seed, dealt, this.kinds, dealtWay, way) = (layout, seed, kinds, kinds, solution, solution);
        present = new bool[kinds.Length];
        Restart();
    }

    public SolitaireLayout Layout { get; }
    public int Seed { get; }
    public IReadOnlyList<TilePosition> Positions => Layout.Positions;
    public int Remaining { get; private set; }
    public bool CanUndo => history.Count > 0;
    public int KindAt(int index) => kinds[index];
    public bool IsPresent(int index) => present[index];
    public bool IsFree(int index) => Layout.IsFree(present, index);

    public bool IsCovered(int index) => Layout.IsCovered(present, index);

    public static SolitaireGame Deal(SolitaireLayout layout, int seed) => Deal(layout, seed, out _);

    internal static SolitaireGame Deal(SolitaireLayout layout, int seed, out IReadOnlyList<TilePair> solution)
    {
        // Find an order in which the layout can be cleared, then give matching faces to that order:
        // every deal has a solution.
        var random = new Random(seed);
        var full = new bool[layout.Positions.Count];
        Array.Fill(full, true);
        var order = ClearingOrder(layout, full, random, tries: 12) ?? SymmetricSolution(layout);

        var pairKinds = Enumerable.Range(0, Tiles.KindCount)
            .Concat(Enumerable.Range(0, Tiles.KindCount)).ToArray();
        random.Shuffle(pairKinds);
        var kinds = new int[layout.Positions.Count];
        for (var i = 0; i < order.Count; i++)
            kinds[order[i].First] = kinds[order[i].Second] = pairKinds[i];
        solution = order;
        return new SolitaireGame(layout, seed, kinds, [.. order]);
    }

    /// <summary>An order, found at random, in which these places can be emptied two at a time; null if none was found.</summary>
    static List<TilePair>? ClearingOrder(SolitaireLayout layout, bool[] from, Random random, int tries)
    {
        int tiles = from.Count(p => p);
        for (var attempt = 0; attempt < tries; attempt++)
        {
            var occupied = (bool[])from.Clone();
            var order = new List<TilePair>(tiles / 2);
            while (order.Count * 2 < tiles)
            {
                var free = Enumerable.Range(0, occupied.Length).Where(i => layout.IsFree(occupied, i)).ToArray();
                if (free.Length < 2) break;
                // Every other try starts from the top, which leaves fewer towers at the end.
                if (attempt % 2 == 1)
                {
                    random.Shuffle(free);
                    free = [.. free.OrderByDescending(i => layout.Positions[i].Layer).Take(2)];
                }
                var first = random.Next(free.Length);
                var second = random.Next(free.Length - 1);
                if (second >= first) second++;
                order.Add(new TilePair(free[first], free[second]));
                occupied[free[first]] = occupied[free[second]] = false;
            }
            if (order.Count * 2 == tiles) return order;
        }
        return null;
    }

    internal static List<TilePair> SymmetricSolution(SolitaireLayout layout)
    {
        var index = layout.Positions.Select((position, index) => (position, index))
            .ToDictionary(tile => tile.position, tile => tile.index);
        var pairs = new List<TilePair>();
        int width = 2 * (layout.Columns - 1);
        if (layout == SolitaireLayout.Turtle)
        {
            // Peel the asymmetric tail and cap first. The rest can be removed
            // in mirrored pairs from the highest layer down and outside in.
            pairs.Add(new(index[new(0, 7, 0)], index[new(28, 7, 0)]));
            pairs.Add(new(index[new(13, 7, 4)], index[new(26, 7, 0)]));
            width = 26;
        }
        foreach (var tile in layout.Positions.Where(tile => tile.X * 2 < width && !(layout == SolitaireLayout.Turtle && tile.X == 0))
                     .OrderByDescending(tile => tile.Layer).ThenBy(tile => tile.X))
            pairs.Add(new TilePair(index[tile], index[tile with { X = width - tile.X }]));
        return pairs;
    }

    public TilePair? FindMatch()
    {
        var firstByKind = new Dictionary<int, int>();
        for (var index = 0; index < kinds.Length; index++)
        {
            if (!IsFree(index)) continue;
            if (!firstByKind.TryAdd(kinds[index], index))
                return new TilePair(firstByKind[kinds[index]], index);
        }
        return null;
    }

    /// <summary>A pair that leads to a cleared board, if a way there can be found; otherwise any free pair.</summary>
    public SolitaireHint? Hint()
    {
        if (FindMatch() is not { } any) return null;
        if (way.Length > 0) return new(way[0], true);
        var answer = SolitaireSolver.Solve(Layout, kinds, present);
        if (answer.CanClear == true) way = [.. answer.Pairs];
        return new(way.Length > 0 ? way[0] : any, answer.CanClear);
    }

    public bool TryRemove(int first, int second)
    {
        if (first == second || !IsFree(first) || !IsFree(second) || kinds[first] != kinds[second])
            return false;
        present[first] = present[second] = false;
        history.Push(new(new TilePair(first, second), null, 0, way));
        Remaining -= 2;
        // Still on the known way (its pairs may be taken early, but not split up)?
        way = way.Any(p => (p.First == first && p.Second == second) || (p.First == second && p.Second == first))
            ? [.. way.Where(p => p.First != first && p.First != second)]
            : [];
        return true;
    }

    /// <summary>
    /// Gives the tiles that are left new places, so that they can all be cleared. False if no order was found,
    /// for example when the last two tiles lie on top of each other.
    /// </summary>
    public bool Shuffle(int seed)
    {
        var random = new Random(seed);
        if (Remaining == 0 || ClearingOrder(Layout, present, random, tries: 60) is not { } order) return false;
        var pairKinds = Enumerable.Range(0, kinds.Length).Where(i => present[i]).Select(i => kinds[i])
            .GroupBy(k => k).SelectMany(g => Enumerable.Repeat(g.Key, g.Count() / 2)).ToArray();
        random.Shuffle(pairKinds);
        history.Push(new(default, kinds, seed, way));
        kinds = (int[])kinds.Clone();
        for (int i = 0; i < order.Count; i++)
            kinds[order[i].First] = kinds[order[i].Second] = pairKinds[i];
        way = [.. order];
        return true;
    }

    public void Undo()
    {
        if (!history.TryPop(out var step)) return;
        way = step.Way;
        if (step.Faces is { } faces)
        {
            kinds = faces;
            return;
        }
        present[step.Pair.First] = present[step.Pair.Second] = true;
        Remaining += 2;
    }

    public void Restart()
    {
        kinds = dealt;
        Array.Fill(present, true);
        history.Clear();
        Remaining = present.Length;
        way = dealtWay;
    }

    /// <summary>The game as a short text, to go on with later: the layout, the deal, then every step.</summary>
    public string Saved => $"1;{Layout.Name};{Seed};" + string.Join(',', history.Reverse()
        .Select(s => s.Faces is null ? $"{s.Pair.First}-{s.Pair.Second}" : $"s{s.Seed}"));

    /// <summary>Plays a saved game again; null if the text isn't one.</summary>
    public static SolitaireGame? Load(string? saved)
    {
        if (saved is null || saved.Length > 4000) return null;
        var parts = saved.Split(';');
        if (parts.Length != 4 || parts[0] != "1" || SolitaireLayout.Named(parts[1]) is not { } layout || !int.TryParse(parts[2], out int seed)) return null;
        var game = Deal(layout, seed);
        foreach (var step in parts[3].Split(',', StringSplitOptions.RemoveEmptyEntries))
        {
            if (step[0] == 's')
            {
                if (!int.TryParse(step.AsSpan(1), out int shuffle) || !game.Shuffle(shuffle)) return null;
                continue;
            }
            var pair = step.Split('-');
            if (pair.Length != 2 || !int.TryParse(pair[0], out int first) || !int.TryParse(pair[1], out int second) || !game.TryRemove(first, second)) return null;
        }
        return game;
    }
}
