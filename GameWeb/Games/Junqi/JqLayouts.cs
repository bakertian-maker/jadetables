namespace GameWeb.Games.Junqi;

/// <summary>Starting arrangements: checking a player's own, and making a sensible random one.</summary>
public static class JqLayouts
{
    /// <summary>True if the layout (in <see cref="JqBoard.SetupCells"/> order) has every piece once and nothing where it may not start.</summary>
    public static bool IsValid(JqSide side, IReadOnlyList<JqType> layout)
    {
        var cells = JqBoard.SetupCells(side);
        if (layout.Count != cells.Count) return false;
        foreach (var t in JqBoard.Types)
            if (layout.Count(x => x == t) != JqBoard.StartCount(t)) return false;
        for (int i = 0; i < cells.Count; i++)
            if (!JqBoard.CanStartAt(layout[i], side, cells[i])) return false;
        return true;
    }

    /// <summary>
    /// A random arrangement in the usual shape: the flag in a headquarters with mines beside it,
    /// a junior officer in the other headquarters, bombs behind the front row, everything else mixed.
    /// </summary>
    public static JqType[] Random(JqSide side, Random rng)
    {
        var cells = JqBoard.SetupCells(side);
        var layout = new JqType?[cells.Count];
        int IndexOf(int cell) => Array.IndexOf(cells.ToArray(), cell);
        var hqs = cells.Where(JqBoard.IsHq).ToList();

        int flagHq = hqs[rng.Next(2)];
        layout[IndexOf(flagHq)] = JqType.Flag;
        int otherHq = hqs.First(h => h != flagHq);
        layout[IndexOf(otherHq)] = rng.Next(2) == 0 ? JqType.Platoon : JqType.Company;

        var mineSpots = cells
            .Where(c => layout[IndexOf(c)] is null && JqBoard.CanStartAt(JqType.Mine, side, c))
            .OrderBy(c => (JqBoard.Roads(flagHq).Contains(c) ? 0 : 1) + rng.NextDouble() * 1.2)
            .Take(3);
        foreach (var c in mineSpots) layout[IndexOf(c)] = JqType.Mine;

        var bombSpots = cells
            .Where(c => layout[IndexOf(c)] is null && JqBoard.RowFromBack(side, c) is >= 1 and <= 4)
            .OrderBy(_ => rng.Next())
            .Take(2);
        foreach (var c in bombSpots) layout[IndexOf(c)] = JqType.Bomb;

        var rest = new List<JqType>();
        foreach (var t in JqBoard.Types)
        {
            int left = JqBoard.StartCount(t) - layout.Count(x => x == t);
            for (int i = 0; i < left; i++) rest.Add(t);
        }
        rest = rest.OrderBy(_ => rng.Next()).ToList();
        for (int i = 0, r = 0; i < layout.Length; i++)
            if (layout[i] is null) layout[i] = rest[r++];

        return layout.Select(t => t!.Value).ToArray();
    }
}
