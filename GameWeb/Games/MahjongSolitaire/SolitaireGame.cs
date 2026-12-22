using GameWeb.Games.Mahjong;

namespace GameWeb.Games.MahjongSolitaire;

// Coordinates use half-tile units so the turtle's head, tail and cap can straddle rows.
public readonly record struct TilePosition(int X, int Y, int Layer);
public readonly record struct TilePair(int First, int Second);

public sealed class SolitaireGame
{
    static readonly IReadOnlyList<TilePosition> Layout = Array.AsReadOnly(BuildTurtle());
    readonly int[] kinds;
    readonly bool[] present;
    readonly Stack<TilePair> history = new();

    SolitaireGame(int[] kinds)
    {
        this.kinds = kinds;
        present = new bool[kinds.Length];
        Restart();
    }

    public IReadOnlyList<TilePosition> Positions => Layout;
    public int Remaining { get; private set; }
    public bool CanUndo => history.Count > 0;
    public int KindAt(int index) => kinds[index];
    public bool IsPresent(int index) => present[index];
    public bool IsFree(int index) => IsFree(Layout, present, index);

    public static SolitaireGame Deal(Random random) => Deal(random, out _);

    internal static SolitaireGame Deal(Random random, out IReadOnlyList<TilePair> solution)
    {
        // Start with an empty-labeled layout and find an order in which it can be cleared.
        // Assign matching faces to that order to guarantee a solution from the initial deal.
        var occupied = new bool[Layout.Count];
        var order = new List<TilePair>(Layout.Count / 2);
        for (var attempt = 0; attempt < 12 && order.Count * 2 < Layout.Count; attempt++)
        {
            Array.Fill(occupied, true);
            order.Clear();
            while (order.Count * 2 < Layout.Count)
            {
                var free = Enumerable.Range(0, Layout.Count)
                    .Where(index => IsFree(Layout, occupied, index)).ToArray();
                if (free.Length < 2) break;
                var first = random.Next(free.Length);
                var second = random.Next(free.Length - 1);
                if (second >= first) second++;
                order.Add(new TilePair(free[first], free[second]));
                occupied[free[first]] = occupied[free[second]] = false;
            }
        }
        if (order.Count * 2 < Layout.Count)
            order = SymmetricSolution();

        var pairKinds = Enumerable.Range(0, Tiles.KindCount)
            .Concat(Enumerable.Range(0, Tiles.KindCount)).ToArray();
        random.Shuffle(pairKinds);
        var kinds = new int[Layout.Count];
        for (var i = 0; i < order.Count; i++)
            kinds[order[i].First] = kinds[order[i].Second] = pairKinds[i];
        solution = order;
        return new SolitaireGame(kinds);
    }

    static List<TilePair> SymmetricSolution()
    {
        var index = Layout.Select((position, index) => (position, index))
            .ToDictionary(tile => tile.position, tile => tile.index);
        // Peel the asymmetric tail and cap first. The rest can be removed
        // in mirrored pairs from the highest layer down and outside in.
        var pairs = new List<TilePair>
        {
            new(index[new(0, 7, 0)], index[new(28, 7, 0)]),
            new(index[new(13, 7, 4)], index[new(26, 7, 0)])
        };
        foreach (var tile in Layout.Where(tile => tile.X is > 0 and < 13)
                     .OrderByDescending(tile => tile.Layer).ThenBy(tile => tile.X))
            pairs.Add(new TilePair(index[tile], index[tile with { X = 26 - tile.X }]));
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

    public bool TryRemove(int first, int second)
    {
        if (first == second || !IsFree(first) || !IsFree(second) || kinds[first] != kinds[second])
            return false;
        present[first] = present[second] = false;
        history.Push(new TilePair(first, second));
        Remaining -= 2;
        return true;
    }

    public void Undo()
    {
        if (!history.TryPop(out var pair)) return;
        present[pair.First] = present[pair.Second] = true;
        Remaining += 2;
    }

    public void Restart()
    {
        Array.Fill(present, true);
        history.Clear();
        Remaining = present.Length;
    }

    internal static bool IsFree(IReadOnlyList<TilePosition> positions, bool[] occupied, int index)
    {
        if ((uint)index >= (uint)occupied.Length || !occupied[index]) return false;
        var tile = positions[index];
        var left = false;
        var right = false;
        for (var i = 0; i < positions.Count; i++)
        {
            if (!occupied[i]) continue;
            var other = positions[i];
            if (Math.Abs(other.Y - tile.Y) >= 2) continue;
            var dx = other.X - tile.X;
            if (other.Layer > tile.Layer && Math.Abs(dx) < 2) return false;
            if (other.Layer != tile.Layer) continue;
            left |= dx == -2;
            right |= dx == 2;
            if (left && right) return false;
        }
        return true;
    }

    static TilePosition[] BuildTurtle()
    {
        var positions = new List<TilePosition>();
        int[] rowWidths = [10, 8, 8, 12, 12, 8, 8, 10];
        for (var row = 0; row < rowWidths.Length; row++)
        {
            var width = rowWidths[row];
            for (var column = 0; column < width; column++)
                positions.Add(new TilePosition(14 - width + column * 2, row * 2, 0));
        }
        positions.AddRange([new(0, 7, 0), new(26, 7, 0), new(28, 7, 0)]);

        for (var layer = 1; layer <= 3; layer++)
        {
            var width = 8 - layer * 2;
            for (var row = 0; row < width; row++)
                for (var column = 0; column < width; column++)
                    positions.Add(new TilePosition(6 + layer * 2 + column * 2, layer * 2 + row * 2, layer));
        }
        positions.Add(new TilePosition(13, 7, 4));
        return positions.OrderBy(position => position.Layer).ThenBy(position => position.Y)
            .ThenBy(position => position.X).ToArray();
    }
}
