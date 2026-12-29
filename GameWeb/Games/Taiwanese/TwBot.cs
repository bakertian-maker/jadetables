using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Taiwanese;

/// <summary>
/// Rule-based computer player. Any complete hand may win, so it plays for speed: the fewest tiles from
/// ready, then the most tiles that help, leaning towards one-suit hands and honour pungs when they are close.
/// Playing safe tiles was tried and measured: with hands this short it neither won nor lost points.
/// That is the Difficult level; the easier ones sometimes play carelessly (<see cref="MjSlips"/>).
/// </summary>
public static class TwBot
{
    public static MjAction Decide(TwGame g, int seat, MjLevel level = MjLevel.Difficult, Random? rng = null)
    {
        rng ??= Random.Shared;
        double slips = MjSlips.Rate(level);
        switch (g.Phase)
        {
            case MjPhase.Turn when g.CurrentSeat == seat:
                return DecideTurn(g, seat, slips, rng);
            case MjPhase.Claim or MjPhase.RobKong:
                var o = g.GetClaimOptions(seat);
                return o is null || (!o.Win && MjSlips.MissesClaim(slips, rng)) ? new MjAction(MjActionType.Pass) : DecideClaim(g, seat, o);
            default:
                return new MjAction(MjActionType.Ready);
        }
    }

    /// <summary>The tile the bot would discard; used for the beginner hint button.</summary>
    public static int SuggestDiscard(TwGame g, int seat) => ChooseDiscard(g, seat);

    static int Shanten(int[] counts, int meldCount) => HandAnalyzer.Shanten(counts, meldCount, TwGame.SetCount);

    static MjAction DecideTurn(TwGame g, int seat, double slips, Random rng)
    {
        var opts = g.GetTurnOptions(seat)!;
        if (opts.CanSelfDraw) return new MjAction(MjActionType.SelfDrawWin);

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        int before = BestAfterDiscard(counts, p.Melds.Count);
        foreach (var k in opts.AddKongs)
        {
            counts[k]--;
            int after = Shanten(counts, p.Melds.Count);
            counts[k]++;
            if (after <= before) return new MjAction(MjActionType.AddKong, k);
        }
        foreach (var k in opts.ConcealedKongs)
        {
            counts[k] -= 4;
            int after = Shanten(counts, p.Melds.Count + 1);
            counts[k] += 4;
            if (after <= before) return new MjAction(MjActionType.ConcealedKong, k);
        }
        return new MjAction(MjActionType.Discard,
            MjSlips.CarelessDiscard(slips, p.Hand, p.Hand, c => Shanten(c, p.Melds.Count), rng) ?? ChooseDiscard(g, seat));
    }

    static MjAction DecideClaim(TwGame g, int seat, TwClaimOptions o)
    {
        if (o.Win) return new MjAction(MjActionType.Win);
        if (g.Phase == MjPhase.RobKong) return new MjAction(MjActionType.Pass);

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        int t = o.Tile;
        int current = Shanten(counts, p.Melds.Count);
        int flush = FlushSuit(p, counts);
        bool breaksFlush = flush >= 0 && Tiles.IsSuited(t) && t / 9 != flush;

        if (o.Kong)
        {
            // The replacement draw is worth having whenever the hand loses nothing.
            counts[t] -= 3;
            int after = Shanten(counts, p.Melds.Count + 1);
            counts[t] += 3;
            if (after <= current && !breaksFlush) return new MjAction(MjActionType.Kong);
        }
        if (o.Pung && !breaksFlush)
        {
            counts[t] -= 2;
            int after = BestAfterDiscard(counts, p.Melds.Count + 1);
            counts[t] += 2;
            if (after < current || (after == current && IsValuableHonour(g, seat, t))) return new MjAction(MjActionType.Pung);
        }
        if (!breaksFlush)
        {
            int bestStart = -1, bestAfter = current;
            foreach (var start in o.Chows)
            {
                for (int k = start; k < start + 3; k++) if (k != t) counts[k]--;
                int after = BestAfterDiscard(counts, p.Melds.Count + 1);
                for (int k = start; k < start + 3; k++) if (k != t) counts[k]++;
                if (after < bestAfter) { bestAfter = after; bestStart = start; }
            }
            if (bestStart >= 0) return new MjAction(MjActionType.Chow, bestStart);
        }
        return new MjAction(MjActionType.Pass);
    }

    static bool IsValuableHonour(TwGame g, int seat, int t) =>
        Tiles.IsDragon(t) || t == Tiles.WindTile(g.SeatWind(seat)) || t == Tiles.WindTile(g.PrevailingWind);

    /// <summary>The suit of a one-suit hand that is nearly there already, or -1.</summary>
    static int FlushSuit(TwPlayer p, int[] counts)
    {
        var perSuit = new int[3];
        int honours = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
            if (Tiles.IsSuited(k)) perSuit[k / 9] += counts[k];
            else honours += counts[k];
        foreach (var m in p.Melds)
            if (Tiles.IsSuited(m.Tile)) perSuit[m.Tile / 9] += 3;
            else honours += 3;
        int suit = Array.IndexOf(perSuit, perSuit.Max());
        bool meldsFit = p.Melds.All(m => Tiles.IsHonor(m.Tile) || m.Tile / 9 == suit);
        return meldsFit && perSuit[suit] + honours >= 13 ? suit : -1;
    }

    static int BestAfterDiscard(int[] counts, int meldCount)
    {
        int best = int.MaxValue;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            counts[k]--;
            best = Math.Min(best, Shanten(counts, meldCount));
            counts[k]++;
        }
        return best;
    }

    static int ChooseDiscard(TwGame g, int seat)
    {
        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        int melds = p.Melds.Count;
        var visible = VisibleCounts(g, counts);
        int flush = FlushSuit(p, counts);

        var shanten = new int[Tiles.KindCount];
        int min = int.MaxValue;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            counts[k]--;
            shanten[k] = Shanten(counts, melds);
            counts[k]++;
            min = Math.Min(min, shanten[k]);
        }

        int bestTile = p.Hand[^1];
        double bestValue = double.MinValue;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            double value = -1000 * shanten[k];
            if (shanten[k] <= min + 1)
            {
                counts[k]--;
                value += 8 * Acceptance(counts, melds, visible, shanten[k]);
                counts[k]++;
            }
            if (flush >= 0 && Tiles.IsSuited(k) && k / 9 != flush) value += min >= 2 ? 1300 : 500;
            if (Tiles.IsHonor(k))
            {
                bool valuable = IsValuableHonour(g, seat, k);
                if (valuable && counts[k] >= 2) value -= 60;
                else if (counts[k] == 1) value += valuable ? 10 : 30;
            }
            else if (Tiles.IsTerminal(k) && counts[k] == 1) value += 12;
            value += Random.Shared.NextDouble();
            if (value > bestValue) { bestValue = value; bestTile = k; }
        }
        return bestTile;
    }

    static int Acceptance(int[] counts, int meldCount, int[] visible, int current)
    {
        int total = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (visible[k] >= 4 || !IsRelevant(counts, k)) continue;
            counts[k]++;
            if (Shanten(counts, meldCount) < current) total += 4 - visible[k];
            counts[k]--;
        }
        return total;
    }

    static bool IsRelevant(int[] counts, int k)
    {
        if (counts[k] > 0) return true;
        if (Tiles.IsHonor(k)) return false;
        for (int n = Math.Max(0, k - 2); n <= Math.Min(26, k + 2); n++)
            if (counts[n] > 0 && Tiles.SameSuit(n, k)) return true;
        return false;
    }

    static int[] VisibleCounts(TwGame g, int[] own)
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
