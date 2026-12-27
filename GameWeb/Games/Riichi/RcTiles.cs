using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Riichi;

/// <summary>
/// Riichi tiles. Each of the 136 tiles has its own number (id): its kind (0..33, as in <see cref="Tiles"/>)
/// times four, plus the copy 0..3. Copy 0 of each five (5m, 5p, 5s) is the red five (赤ドラ) when red
/// fives are in play. Analysis works on kinds; ids are kept so red fives and discards can be shown.
/// </summary>
public static class RcTiles
{
    public const int Count = 136;
    public const int FiveM = 4, FiveP = 13, FiveS = 22;

    public static int Kind(int id) => id / 4;

    /// <summary>Is this one of the three red fives?</summary>
    public static bool IsRed(int id) => id % 4 == 0 && Kind(id) is FiveM or FiveP or FiveS;

    /// <summary>The kind that a dora indicator shows is dora: the next in its suit (9 → 1), E → S → W → N → E, white → green → red → white.</summary>
    public static int DoraFrom(int indicatorKind) => indicatorKind switch
    {
        < 27 => indicatorKind / 9 * 9 + (indicatorKind % 9 + 1) % 9,
        Tiles.North => Tiles.East,
        < 31 => indicatorKind + 1,
        Tiles.White => Tiles.Green,
        Tiles.Green => Tiles.Red,
        _ => Tiles.White,
    };

    public static int[] KindCounts(IEnumerable<int> ids)
    {
        var c = new int[Tiles.KindCount];
        foreach (var id in ids) c[Kind(id)]++;
        return c;
    }

    /// <summary>
    /// Test helper: tiles in compact notation (m, p, s, z as in <see cref="Tiles.Parse"/>), with 0 for a
    /// red five, e.g. "123m406p789s1155z". Each call hands out copies in order, red fives as copy 0.
    /// </summary>
    public static List<int> Parse(string text, int[]? used = null)
    {
        used ??= new int[Tiles.KindCount];
        var result = new List<int>();
        var pending = new List<int>();
        foreach (var ch in text)
        {
            if (char.IsDigit(ch)) { pending.Add(ch - '0'); continue; }
            int offset = ch switch { 'm' => 0, 'p' => 9, 's' => 18, 'z' => 27, _ => throw new FormatException($"Unknown suit '{ch}'") };
            foreach (var n in pending)
            {
                if (n == 0)
                {
                    int five = offset + 4;
                    result.Add(five * 4);   // the red copy
                    continue;
                }
                int kind = offset + n - 1;
                // Fives other than the red one use copies 1..3.
                int copy = used[kind] + (kind is FiveM or FiveP or FiveS ? 1 : 0);
                if (copy > 3) throw new FormatException($"Too many of {kind}");
                used[kind]++;
                result.Add(kind * 4 + copy);
            }
            pending.Clear();
        }
        if (pending.Count > 0) throw new FormatException("Digits without suit");
        return result;
    }
}

/// <summary>Shanten and waits for riichi hands: standard shape, seven pairs and thirteen orphans.</summary>
public static class RcHand
{
    /// <summary>Tiles away from ready (0 ready, -1 complete), counting seven pairs and thirteen orphans.</summary>
    public static int Shanten(int[] counts, int meldCount)
    {
        int s = HandAnalyzer.Shanten(counts, meldCount);   // standard, and thirteen orphans with no melds
        if (meldCount == 0) s = Math.Min(s, SevenPairsShanten(counts));
        return s;
    }

    public static int SevenPairsShanten(int[] counts)
    {
        int pairs = 0, kinds = 0;
        foreach (var n in counts)
        {
            if (n >= 1) kinds++;
            if (n >= 2) pairs++;
        }
        return 6 - pairs + Math.Max(0, 7 - kinds);
    }

    public static bool IsSevenPairs(int[] counts) => counts.Sum() == 14 && counts.Count(n => n == 2) == 7;

    /// <summary>
    /// The kinds that would complete a 13-tile (less melds) hand. A kind the player already holds all four
    /// of (hand and melds) can't be won on and isn't counted.
    /// </summary>
    public static List<int> Waits(int[] counts, IReadOnlyList<RcMeld> melds)
    {
        var waits = new List<int>();
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            int held = counts[k] + melds.Sum(m => m.Tiles.Count(t => RcTiles.Kind(t) == k));
            if (held >= 4) continue;
            counts[k]++;
            if (Shanten(counts, melds.Count) == -1) waits.Add(k);
            counts[k]--;
        }
        return waits;
    }
}

/// <summary>A called or concealed-kong set. <paramref name="Kind"/> is the lowest kind for a chi.</summary>
public sealed record RcMeld(MeldType Type, int Kind, IReadOnlyList<int> Tiles, bool Concealed, int ClaimedTile = -1, int FromSeat = -1);
