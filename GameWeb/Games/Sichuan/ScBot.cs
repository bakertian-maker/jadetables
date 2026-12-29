using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Sichuan;

/// <summary>
/// Rule-based computer player for Sichuan mahjong. Declares its shortest suit missing, throws that suit
/// out first, then discards to get closer to a ready hand (standard or seven pairs), leaning towards a
/// one-suit hand when most of its tiles are already in one suit. Always takes a win and kongs it can afford.
/// That is the Difficult level; the easier ones sometimes play carelessly (<see cref="MjSlips"/>).
/// </summary>
public static class ScBot
{
    public static ScAction Decide(ScGame g, int seat, MjLevel level = MjLevel.Difficult, Random? rng = null)
    {
        rng ??= Random.Shared;
        double slips = MjSlips.Rate(level);
        switch (g.Phase)
        {
            case ScPhase.ChooseMissing:
                return new ScAction(ScActionType.ChooseMissing, ScGame.SuggestMissing(g.Players[seat].Hand));
            case ScPhase.Turn when g.CurrentSeat == seat:
                return DecideTurn(g, seat, slips, rng);
            case ScPhase.Claim or ScPhase.RobKong:
                var o = g.GetClaimOptions(seat);
                return o is null || (!o.Win && MjSlips.MissesClaim(slips, rng)) ? new ScAction(ScActionType.Pass) : DecideClaim(g, seat, o);
            default:
                return new ScAction(ScActionType.Ready);
        }
    }

    /// <summary>The tile the bot would discard; used for the beginner hint button.</summary>
    public static int SuggestDiscard(ScGame g, int seat) => ChooseDiscard(g, seat, g.GetTurnOptions(seat)!);

    /// <summary>Tiles away from ready (0 = ready, -1 = complete), counting seven pairs when there are no melds.</summary>
    public static int Shanten(int[] counts, int meldCount)
    {
        int s = HandAnalyzer.Shanten(counts, meldCount);
        if (meldCount == 0) s = Math.Min(s, SevenPairsShanten(counts));
        return s;
    }

    static int SevenPairsShanten(int[] counts)
    {
        int pairs = 0, kinds = 0;
        foreach (var c in counts)
        {
            if (c > 0) kinds++;
            if (c >= 2) pairs++;
        }
        return 6 - pairs + Math.Max(0, 7 - kinds);
    }

    static ScAction DecideTurn(ScGame g, int seat, double slips, Random rng)
    {
        var opts = g.GetTurnOptions(seat)!;
        if (opts.CanSelfDraw) return new ScAction(ScActionType.SelfDrawWin);

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        if (!opts.MustDiscardMissing)
        {
            if (opts.AddKongs.Count > 0) return new ScAction(ScActionType.AddKong, opts.AddKongs[0]);
            foreach (var k in opts.ConcealedKongs)
            {
                int before = BestAfterDiscard(counts, p.Melds.Count, p.Missing);
                counts[k] -= 4;
                int after = Shanten(counts, p.Melds.Count + 1);
                counts[k] += 4;
                if (after <= before) return new ScAction(ScActionType.ConcealedKong, k);
            }
        }
        return new ScAction(ScActionType.Discard,
            MjSlips.CarelessDiscard(slips, opts.Discardable, p.Hand, c => Shanten(c, p.Melds.Count), rng) ?? ChooseDiscard(g, seat, opts));
    }

    static ScAction DecideClaim(ScGame g, int seat, ScClaimOptions o)
    {
        if (o.Win) return new ScAction(ScActionType.Win);
        if (g.Phase == ScPhase.RobKong) return new ScAction(ScActionType.Pass);

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        int t = o.Tile;
        int current = Shanten(counts, p.Melds.Count);
        // A hand chasing seven pairs gives that up by claiming, so keep it concealed when close.
        if (p.Melds.Count == 0 && SevenPairsShanten(counts) <= 1 && SevenPairsShanten(counts) < HandAnalyzer.Shanten(counts, 0))
            return new ScAction(ScActionType.Pass);

        if (o.Kong)
        {
            counts[t] -= 3;
            int after = Shanten(counts, p.Melds.Count + 1);
            counts[t] += 3;
            if (after <= current) return new ScAction(ScActionType.Kong);
        }
        if (o.Pung)
        {
            counts[t] -= 2;
            int after = BestAfterDiscard(counts, p.Melds.Count + 1, p.Missing);
            counts[t] += 2;
            if (after < current || (after == current && FlushSuit(p, counts) is int fs && ScScoring.SuitOf(t) == fs))
                return new ScAction(ScActionType.Pung);
        }
        return new ScAction(ScActionType.Pass);
    }

    /// <summary>The suit to keep for a one-suit hand, if most of the hand is already in it.</summary>
    static int? FlushSuit(ScPlayer p, int[] counts)
    {
        var perSuit = new int[3];
        for (int k = 0; k < ScGame.TileKinds; k++) perSuit[ScScoring.SuitOf(k)] += counts[k];
        var meldSuits = p.Melds.Select(m => ScScoring.SuitOf(m.Tile)).Distinct().ToList();
        foreach (var m in p.Melds) perSuit[ScScoring.SuitOf(m.Tile)] += 3;
        int best = Array.IndexOf(perSuit, perSuit.Max());
        if (meldSuits.Any(s => s != best)) return null;
        return perSuit[best] >= 10 ? best : null;
    }

    static int BestAfterDiscard(int[] counts, int meldCount, int missing)
    {
        int best = int.MaxValue;
        for (int k = 0; k < ScGame.TileKinds; k++)
        {
            if (counts[k] == 0) continue;
            counts[k]--;
            int s = Shanten(counts, meldCount);
            // Holding the missing suit means the hand cannot win yet.
            if (ScScoring.HoldsSuit(counts, missing)) s += 1;
            best = Math.Min(best, s);
            counts[k]++;
        }
        return best == int.MaxValue ? Shanten(counts, meldCount) : best;
    }

    static int ChooseDiscard(ScGame g, int seat, ScTurnOptions opts)
    {
        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        var visible = VisibleCounts(g, counts);

        if (opts.MustDiscardMissing)
        {
            // Throw the missing-suit tile least useful to others: the most visible, then a terminal.
            return opts.Discardable
                .OrderByDescending(t => visible[t])
                .ThenByDescending(t => Tiles.IsTerminal(t) ? 1 : 0)
                .ThenBy(t => counts[t])
                .First();
        }

        int meldCount = p.Melds.Count;
        int? flush = FlushSuit(p, counts);
        var shanten = new Dictionary<int, int>();
        int minShanten = int.MaxValue;
        foreach (var k in opts.Discardable)
        {
            counts[k]--;
            shanten[k] = Shanten(counts, meldCount);
            counts[k]++;
            minShanten = Math.Min(minShanten, shanten[k]);
        }

        int bestTile = opts.Discardable[0];
        double bestValue = double.MinValue;
        foreach (var k in opts.Discardable)
        {
            double value = -1000 * shanten[k];
            if (shanten[k] <= minShanten + 1)
            {
                counts[k]--;
                value += 8 * Acceptance(counts, meldCount, visible, shanten[k], p.Missing);
                counts[k]++;
            }
            if (flush is int fs && ScScoring.SuitOf(k) != fs) value += minShanten >= 2 ? 1400 : 600;
            if (Tiles.IsTerminal(k) && counts[k] == 1) value += 15;
            value += Random.Shared.NextDouble();
            if (value > bestValue) { bestValue = value; bestTile = k; }
        }
        return bestTile;
    }

    static int Acceptance(int[] counts, int meldCount, int[] visible, int current, int missing)
    {
        int total = 0;
        for (int k = 0; k < ScGame.TileKinds; k++)
        {
            if (visible[k] >= 4 || ScScoring.SuitOf(k) == missing) continue;
            counts[k]++;
            if (Shanten(counts, meldCount) < current) total += 4 - visible[k];
            counts[k]--;
        }
        return total;
    }

    static int[] VisibleCounts(ScGame g, int[] own)
    {
        var v = (int[])own.Clone();
        foreach (var p in g.Players)
        {
            foreach (var d in p.Discards) if (!d.Claimed) v[d.Tile]++;
            foreach (var m in p.Melds) foreach (var t in m.TilesInMeld) v[t]++;
        }
        for (int k = 0; k < v.Length; k++) v[k] = Math.Min(v[k], 4);
        return v;
    }
}
