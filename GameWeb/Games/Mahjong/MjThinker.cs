namespace GameWeb.Games.Mahjong;

/// <summary>
/// The Difficult computer player's judgement in Hong Kong mahjong: roughly how many points a hand is worth, from
/// the tiles still unseen and the turns left. Hands one step from ready are worked out tile by tile with the
/// game's own scoring; hands further away are judged by the kinds of hand they could become. It uses only what
/// the player can see. Make a new one for every decision.
/// Tried for the Taiwanese and Sichuan games too: measured over hundreds of matches it was no better than their bots.
/// </summary>
/// <param name="others">How often, per round, another player's win ends the hand.</param>
public abstract class MjThinker(int[] visible, double rounds, double others)
{
    /// <summary>Others keep back or claim many of the tiles a player waits for.</summary>
    const double DiscardShare = 0.55;

    readonly int[] _left = visible.Select(v => Math.Max(0, 4 - v)).ToArray();
    readonly double _unseen = Math.Max(1, visible.Sum(v => Math.Max(0, 4 - v)));
    readonly Dictionary<(UInt128, int), double> _ready = [];
    readonly Dictionary<(UInt128, int, int), (double, double)> _worth = [];

    protected double Rounds { get; } = Math.Max(0.25, rounds);
    protected int Left(int kind) => _left[kind];

    protected abstract int Shanten(int[] counts, int meldCount);

    /// <summary>Points won with this complete hand on a discard, and in total when self-drawn; 0 if it may not win.</summary>
    protected abstract (double OnDiscard, double SelfDrawn) Worth(int[] counts, IReadOnlyList<Meld> melds, int winTile);

    /// <summary>
    /// Points to expect from the best kind of hand this could become. Ready or one step away
    /// (<paramref name="steps"/> 0 or 1), the hand as it stands is already worked out exactly, so only others count.
    /// </summary>
    protected abstract double Outlook(int[] counts, IReadOnlyList<Meld> melds, int steps);

    /// <summary>Points to expect from a hand waiting for its next tile.</summary>
    public double Value(int[] counts, IReadOnlyList<Meld> melds)
    {
        int n = Shanten(counts, melds.Count);
        double exact = n switch
        {
            <= 0 => Ready(counts, melds, Rounds),
            1 => OneAway(counts, melds),
            _ => 0,
        };
        return Math.Max(exact, Outlook(counts, melds, Math.Max(0, n)));
    }

    /// <summary>The best tile to throw from a hand that has just drawn or claimed, and what is left is worth.</summary>
    public (int Tile, double Value) BestDiscard(int[] counts, IReadOnlyList<Meld> melds, Func<int, double> danger)
    {
        int best = -1;
        double bestValue = double.MinValue;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            counts[k]--;
            double v = Value(counts, melds) - danger(k);
            counts[k]++;
            if (v > bestValue) { bestValue = v; best = k; }
        }
        return (best, bestValue);
    }

    double Ready(int[] counts, IReadOnlyList<Meld> melds, double rounds)
    {
        bool orphans = ChasesOrphans(counts, melds);
        double discard = 0, self = 0, tiles = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (_left[k] == 0 || counts[k] >= 4 || !(Near(counts, k) || orphans && Tiles.IsTerminalOrHonor(k))) continue;
            counts[k]++;
            if (Shanten(counts, melds.Count) == -1)
            {
                var (d, s) = CachedWorth(counts, melds, k);
                if (s > 0) self += _left[k] * s;
                if (d > 0) discard += _left[k] * d * 3 * DiscardShare;
                tiles += _left[k] * ((s > 0 ? 1 : 0) + (d > 0 ? 3 * DiscardShare : 0));
            }
            counts[k]--;
        }
        if (tiles == 0) return 0;
        double chance = InTime(tiles / _unseen, rounds);
        return chance * (discard + self) / tiles;
    }

    double OneAway(int[] counts, IReadOnlyList<Meld> melds)
    {
        bool orphans = ChasesOrphans(counts, melds);
        double sum = 0, tiles = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (_left[k] == 0 || counts[k] >= 4 || !(Near(counts, k) || orphans && Tiles.IsTerminalOrHonor(k))) continue;
            counts[k]++;
            if (Shanten(counts, melds.Count) == 0)
            {
                double best = 0;
                for (int d = 0; d < Tiles.KindCount; d++)
                {
                    if (counts[d] == 0 || d == k) continue;
                    counts[d]--;
                    if (Shanten(counts, melds.Count) == 0) best = Math.Max(best, ReadyLater(counts, melds));
                    counts[d]++;
                }
                if (best > 0) { sum += _left[k] * best; tiles += _left[k]; }
            }
            counts[k]--;
        }
        if (tiles == 0) return 0;
        double chance = InTime(1.3 * tiles / _unseen, Rounds);   // some of these tiles can also be claimed
        return chance * sum / tiles;
    }

    double ReadyLater(int[] counts, IReadOnlyList<Meld> melds)
    {
        var key = (Key(counts), MeldKey(melds));
        if (_ready.TryGetValue(key, out var v)) return v;
        return _ready[key] = Ready(counts, melds, Rounds * 0.55);
    }

    (double, double) CachedWorth(int[] counts, IReadOnlyList<Meld> melds, int k)
    {
        var key = (Key(counts), MeldKey(melds), k);
        if (_worth.TryGetValue(key, out var v)) return v;
        return _worth[key] = Worth(counts, melds, k);
    }

    static int MeldKey(IReadOnlyList<Meld> melds)
    {
        int key = 0;
        foreach (var m in melds) key = key * 103 + (int)m.Type * 34 + m.Tile + 1;
        return key;
    }

    static UInt128 Key(int[] counts)
    {
        UInt128 key = 0;
        foreach (var c in counts) key = key * 5 + (UInt128)c;
        return key;
    }

    /// <summary>
    /// The chance that a ready hand wins, and how much of it is left for each step further away, with this many
    /// rounds to go. Fitted to thousands of hands played by the Medium level.
    /// </summary>
    protected abstract (double Ready, double PerStep) Odds(double rounds);

    /// <summary>The chance of finishing a hand this many steps from ready before anyone else does.</summary>
    /// <param name="speed">How quick the very next step is, compared with usual.</param>
    /// <param name="ease">How easy every step is, compared with a hand that takes whatever comes.</param>
    protected double Chance(int steps, double speed = 1, double ease = 1)
    {
        var (ready, perStep) = Odds(Rounds);
        return ready * Math.Pow(perStep * ease, Math.Max(0, steps)) * Math.Pow(speed, 2 * (1 - perStep)) * Math.Sqrt(ease);
    }

    /// <summary>The chance of an event with this rate per round, before another player wins or the wall runs out.</summary>
    double InTime(double rate, double rounds) => rate / (rate + others) * (1 - Math.Exp(-(rate + others) * rounds));

    /// <summary>How many unseen tiles bring this hand closer.</summary>
    protected int Acceptance(int[] counts, int current, Func<int[], int> distance)
    {
        int total = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (_left[k] == 0 || counts[k] >= 4 || !Near(counts, k)) continue;
            counts[k]++;
            if (distance(counts) < current) total += _left[k];
            counts[k]--;
        }
        return total;
    }

    /// <summary>More unseen useful tiles than usual at this distance make a hand quicker, fewer make it slower.</summary>
    protected static double Speed(int acceptance, int steps)
    {
        double usual = steps switch { <= 0 => 6, 1 => 15, 2 => 26, _ => 38 };
        return Math.Clamp(1 + 0.3 * (acceptance / usual - 1), 0.75, 1.25);
    }

    /// <summary>Thirteen orphans is the one hand that waits for tiles unlike any it holds.</summary>
    static bool ChasesOrphans(int[] counts, IReadOnlyList<Meld> melds) =>
        melds.Count == 0 && Tiles.Orphans.Count(k => counts[k] > 0) >= 11;

    static bool Near(int[] counts, int k)
    {
        if (counts[k] > 0) return true;
        if (Tiles.IsHonor(k)) return false;
        for (int n = Math.Max(0, k - 2); n <= Math.Min(26, k + 2); n++)
            if (counts[n] > 0 && Tiles.SameSuit(n, k)) return true;
        return false;
    }

    /// <summary>Steps from ready for a hand of nothing but pungs.</summary>
    protected static int PungShanten(int[] counts, int meldCount, int setCount)
    {
        int threes = 0, twos = 0;
        foreach (var c in counts) if (c >= 3) threes++; else if (c == 2) twos++;
        int need = setCount - meldCount;
        threes = Math.Min(threes, need);
        int pairSets = Math.Min(Math.Max(0, twos - 1), need - threes);
        return 2 * (need - threes) - pairSets - (twos > 0 ? 1 : 0);
    }

    /// <summary>How likely an opponent is to win on this tile, from what everyone can see.</summary>
    /// <param name="turn">Tiles this opponent has thrown so far.</param>
    public static double WinsOn(int tile, IReadOnlyList<Meld> melds, IReadOnlyList<DiscardTile> discards, int visible, int turn)
    {
        int open = melds.Count(m => !m.Concealed);
        double ready = Math.Clamp(0.028 * turn - 0.05 + 0.13 * open, 0.01, 0.9);
        double hit = Tiles.IsHonor(tile) ? (visible >= 4 ? 0 : visible == 3 ? 0.003 : visible == 2 ? 0.0075 : 0.0125)
            : Tiles.IsTerminal(tile) ? 0.011 : 0.0175;
        if (discards.Any(d => d.Tile == tile)) hit *= 0.15;
        if (open >= 2)
        {
            var suits = melds.Where(m => Tiles.IsSuited(m.Tile)).Select(m => m.Tile / 9).Distinct().ToList();
            if (suits.Count == 1 && Tiles.IsSuited(tile))
            {
                // One suit so far. If that suit is missing from the throws, it is probably a one-suit hand.
                bool keeps = discards.TakeLast(8).Count(d => Tiles.IsSuited(d.Tile) && d.Tile / 9 == suits[0]) <= 1;
                if (keeps) hit *= tile / 9 == suits[0] ? 1.9 : 0.35;
            }
        }
        return ready * hit;
    }
}
