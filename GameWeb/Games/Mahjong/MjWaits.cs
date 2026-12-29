namespace GameWeb.Games.Mahjong;

/// <summary>How a tile that completes the hand may be won: on anything, only by drawing it, or not at all (too few faan).</summary>
public enum MjWaitWin { Any, SelfDraw, None }

/// <summary>A tile that completes a ready hand, and how many of the four this player hasn't seen yet.</summary>
public sealed record MjWait(int Tile, int Left, MjWaitWin Win);

/// <summary>
/// The tiles a ready hand is waiting for, shown to its owner in Hong Kong, Taiwanese and Sichuan mahjong.
/// Uses only what that player can see: their hand, the discards and the sets on the table.
/// </summary>
public sealed class MjWaits(IReadOnlyList<int> hand, IReadOnlyList<Meld> melds, int[] onTable, Func<int[], int> shanten, Func<int[], int, MjWaitWin> win)
{
    static readonly IReadOnlyDictionary<int, IReadOnlyList<MjWait>> Nothing = new Dictionary<int, IReadOnlyList<MjWait>>();

    readonly int[] _counts = Tiles.ToCounts(hand);
    readonly int[] _held = Tiles.ToCounts(hand.Concat(melds.SelectMany(m => m.TilesInMeld)).ToList());
    readonly int[] _seen = Tiles.ToCounts(hand).Zip(onTable, (a, b) => a + b).ToArray();

    /// <summary>Tiles face up on the table: discards nobody claimed, and everyone's sets.</summary>
    public static int[] OnTable(IEnumerable<(IEnumerable<DiscardTile> Discards, IEnumerable<Meld> Melds)> players)
    {
        var seen = new int[Tiles.KindCount];
        foreach (var (discards, melds) in players)
        {
            foreach (var d in discards) if (!d.Claimed) seen[d.Tile]++;
            foreach (var m in melds) foreach (var t in m.TilesInMeld) seen[t]++;
        }
        return seen;
    }

    /// <summary>What the hand waits for between turns; empty if it is not ready, or holds a tile still to be discarded.</summary>
    public IReadOnlyList<MjWait> Now() => hand.Count % 3 == 1 ? Find() : [];

    /// <summary>For each tile whose discard leaves the hand ready: what it would then wait for.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<MjWait>> AfterDiscard()
    {
        if (hand.Count % 3 != 2 || shanten(_counts) > 0) return Nothing;
        var after = new Dictionary<int, IReadOnlyList<MjWait>>();
        foreach (var tile in hand.Distinct())
        {
            // The discarded tile is still one this player has seen and can't draw again, so only the hand changes.
            _counts[tile]--;
            if (Find() is { Count: > 0 } waits) after[tile] = waits;
            _counts[tile]++;
        }
        return after;
    }

    List<MjWait> Find()
    {
        var waits = new List<MjWait>();
        if (shanten(_counts) != 0) return waits;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (_held[k] >= 4) continue;   // this player has all four
            _counts[k]++;
            if (shanten(_counts) == -1) waits.Add(new MjWait(k, Math.Max(0, 4 - _seen[k]), win(_counts, k)));
            _counts[k]--;
        }
        return waits;
    }
}
