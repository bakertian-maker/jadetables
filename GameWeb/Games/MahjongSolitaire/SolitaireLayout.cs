namespace GameWeb.Games.MahjongSolitaire;

/// <summary>
/// Where the 136 tiles lie. The turtle is wide; the tower is only eight tiles across, so on a phone held upright its
/// tiles are about twice as big.
/// </summary>
public sealed class SolitaireLayout
{
    public static readonly SolitaireLayout Turtle = new("turtle", 15, 8, BuildTurtle());
    public static readonly SolitaireLayout Tower = new("tower", 8, 10, BuildTower());

    /// <summary>For each tile, the tiles lying on it and the ones touching its left and right side.</summary>
    readonly int[][] _above, _left, _right;

    SolitaireLayout(string name, int columns, int rows, TilePosition[] positions)
    {
        (Name, Columns, Rows, Positions) = (name, columns, rows, Array.AsReadOnly(positions));
        _above = Find((tile, other) => other.Layer > tile.Layer && Math.Abs(other.X - tile.X) < 2);
        _left = Find((tile, other) => other.Layer == tile.Layer && other.X - tile.X == -2);
        _right = Find((tile, other) => other.Layer == tile.Layer && other.X - tile.X == 2);

        int[][] Find(Func<TilePosition, TilePosition, bool> touches) =>
            [.. positions.Select(tile => Enumerable.Range(0, positions.Length)
                .Where(i => Math.Abs(positions[i].Y - tile.Y) < 2 && touches(tile, positions[i])).ToArray())];
    }

    /// <summary>Short and fixed: saved games name it.</summary>
    public string Name { get; }
    /// <summary>The size of the bottom layer, in tiles.</summary>
    public int Columns { get; }
    public int Rows { get; }
    public IReadOnlyList<TilePosition> Positions { get; }

    public static SolitaireLayout? Named(string name) => name == Turtle.Name ? Turtle : name == Tower.Name ? Tower : null;

    /// <summary>Nothing on top, and the left or the right side open.</summary>
    public bool IsFree(bool[] present, int tile) =>
        (uint)tile < (uint)present.Length && present[tile]
        && !IsCovered(present, tile) && !(Any(_left[tile], present) && Any(_right[tile], present));

    public bool IsCovered(bool[] present, int tile) => Any(_above[tile], present);

    static bool Any(int[] tiles, bool[] present)
    {
        foreach (int tile in tiles)
            if (present[tile]) return true;
        return false;
    }

    static TilePosition[] BuildTurtle()
    {
        var positions = new List<TilePosition>();
        int[] rowWidths = [10, 8, 8, 12, 12, 8, 8, 10];
        for (var row = 0; row < rowWidths.Length; row++)
            for (var column = 0; column < rowWidths[row]; column++)
                positions.Add(new TilePosition(14 - rowWidths[row] + column * 2, row * 2, 0));
        positions.AddRange([new(0, 7, 0), new(26, 7, 0), new(28, 7, 0)]);
        for (var layer = 1; layer <= 3; layer++)
            AddBlock(positions, 6 + layer * 2, layer * 2, 8 - layer * 2, 8 - layer * 2, layer);
        positions.Add(new TilePosition(13, 7, 4));
        return InOrder(positions);
    }

    static TilePosition[] BuildTower()
    {
        var positions = new List<TilePosition>();
        AddBlock(positions, 0, 0, 8, 10, 0);
        AddBlock(positions, 2, 4, 6, 6, 1);
        AddBlock(positions, 4, 6, 4, 4, 2);
        AddBlock(positions, 6, 8, 2, 2, 3);
        return InOrder(positions);
    }

    static void AddBlock(List<TilePosition> positions, int x, int y, int columns, int rows, int layer)
    {
        for (var row = 0; row < rows; row++)
            for (var column = 0; column < columns; column++)
                positions.Add(new TilePosition(x + column * 2, y + row * 2, layer));
    }

    static TilePosition[] InOrder(List<TilePosition> positions) =>
        [.. positions.OrderBy(p => p.Layer).ThenBy(p => p.Y).ThenBy(p => p.X)];
}
