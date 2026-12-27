using GameWeb.Games.Junqi;

namespace GameWeb.Games.Junqi4;

/// <summary>Starting arrangements for four-player Junqi: the same rules and shapes as two-player Junqi.</summary>
public static class J4Layouts
{
    public static bool IsValid(int seat, IReadOnlyList<JqType> layout)
    {
        var cells = J4Board.SetupCells(seat);
        if (layout.Count != cells.Count) return false;
        foreach (var t in JqBoard.Types)
            if (layout.Count(x => x == t) != JqBoard.StartCount(t)) return false;
        for (int i = 0; i < cells.Count; i++)
            if (!J4Board.CanStartAt(layout[i], cells[i])) return false;
        return true;
    }

    /// <summary>
    /// A two-player layout carried over: both games list the 25 posts in the same order (front row
    /// first, by local position), so a sensible random two-player arrangement fits an arm as it is.
    /// </summary>
    public static JqType[] Random(int seat, Random rng) => JqLayouts.Random(JqSide.Red, rng);
}
