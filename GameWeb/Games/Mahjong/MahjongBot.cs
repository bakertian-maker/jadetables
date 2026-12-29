namespace GameWeb.Games.Mahjong;

/// <summary>
/// Rule-based computer player. Discards to get closer to a ready hand (shanten, then tile acceptance),
/// and steers towards hands that reach the faan minimum: one-suit hands, all pungs, and honour pungs.
/// That is the Medium level. Beginner often plays carelessly (<see cref="MjSlips"/>). Difficult works out the last
/// steps exactly (<see cref="MjThinker"/>): what each hand would score, and what each discard might cost.
/// </summary>
public static class MahjongBot
{
    enum Plan { Open, Flush, Pungs }

    public static MjAction Decide(MahjongGame g, int seat, MjLevel level = MjLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        double slips = level == MjLevel.Beginner ? 0.3 : 0;   // the faan minimum already makes careless hands hard to win
        switch (g.Phase)
        {
            case MjPhase.Turn when g.CurrentSeat == seat:
                return (level == MjLevel.Difficult ? ExpertTurn(g, seat) : null) ?? DecideTurn(g, seat, slips, rng);
            case MjPhase.Claim or MjPhase.RobKong:
                var o = g.GetClaimOptions(seat);
                if (o is null || (!o.Win && MjSlips.MissesClaim(slips, rng))) return new MjAction(MjActionType.Pass);
                return (level == MjLevel.Difficult ? ExpertClaim(g, seat, o) : null) ?? DecideClaim(g, seat, o);
            default:
                return new MjAction(MjActionType.Ready);
        }
    }

    /// <summary>The tile the bot would discard; used for the beginner hint button.</summary>
    public static int SuggestDiscard(MahjongGame g, int seat) => ChooseDiscard(g, seat);

    static MjAction DecideTurn(MahjongGame g, int seat, double slips, Random rng)
    {
        var opts = g.GetTurnOptions(seat)!;
        if (opts.CanSelfDraw) return new MjAction(MjActionType.SelfDrawWin);

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        if (opts.AddKongs.Count > 0) return new MjAction(MjActionType.AddKong, opts.AddKongs[0]);
        foreach (var k in opts.ConcealedKongs)
        {
            int before = BestAfterDiscard(counts, p.Melds.Count);
            counts[k] -= 4;
            int after = HandAnalyzer.Shanten(counts, p.Melds.Count + 1);
            counts[k] += 4;
            if (after <= before) return new MjAction(MjActionType.ConcealedKong, k);
        }
        return new MjAction(MjActionType.Discard,
            MjSlips.CarelessDiscard(slips, p.Hand, p.Hand, c => HandAnalyzer.Shanten(c, p.Melds.Count), rng) ?? ChooseDiscard(g, seat));
    }

    /// <summary>The best move when the hand is ready or one step away; null when it is further off.</summary>
    static MjAction? ExpertTurn(MahjongGame g, int seat)
    {
        var opts = g.GetTurnOptions(seat)!;
        if (opts.CanSelfDraw) return null;

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        if (BestAfterDiscard(counts, p.Melds.Count) > 1) return null;
        var visible = VisibleCounts(g, seat, counts);
        var think = new Thinker(g, seat, visible);
        var (tile, value) = think.BestDiscard(counts, p.Melds, k => Danger(g, seat, k, visible));
        foreach (var k in opts.AddKongs.Concat(opts.ConcealedKongs))
        {
            bool add = opts.AddKongs.Contains(k);
            int used = add ? 1 : 4;
            var melds = p.Melds.Where(m => !add || m.Tile != k || m.Type != MeldType.Pung).Append(new Meld(MeldType.Kong, k, !add)).ToList();
            counts[k] -= used;
            double after = think.Value(counts, melds);
            counts[k] += used;
            if (after >= value) return new MjAction(add ? MjActionType.AddKong : MjActionType.ConcealedKong, k);
        }
        return new MjAction(MjActionType.Discard, tile);
    }

    /// <summary>Whether to claim when the hand is ready or one step away; null when it is further off.</summary>
    static MjAction? ExpertClaim(MahjongGame g, int seat, ClaimOptions o)
    {
        if (o.Win || g.Phase == MjPhase.RobKong) return null;

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        if (HandAnalyzer.Shanten(counts, p.Melds.Count) > 1) return null;
        var visible = VisibleCounts(g, seat, counts);
        var think = new Thinker(g, seat, visible);
        var best = new MjAction(MjActionType.Pass);
        double bestValue = think.Value(counts, p.Melds) * 1.05 + 0.02;   // a claim shows the hand, so it must be worth it
        void Try(MjAction action, Meld meld, int[] from)
        {
            foreach (var k in from) counts[k]--;
            List<Meld> melds = [.. p.Melds, meld];
            double v = action.Type == MjActionType.Kong
                ? think.Value(counts, melds)
                : think.BestDiscard(counts, melds, k => Danger(g, seat, k, visible)).Value;
            foreach (var k in from) counts[k]++;
            if (v > bestValue) { bestValue = v; best = action; }
        }
        int t = o.Tile;
        if (o.Pung) Try(new MjAction(MjActionType.Pung), new Meld(MeldType.Pung, t, false), [t, t]);
        if (o.Kong) Try(new MjAction(MjActionType.Kong), new Meld(MeldType.Kong, t, false), [t, t, t]);
        foreach (var start in o.Chows)
            Try(new MjAction(MjActionType.Chow, start), new Meld(MeldType.Chow, start, false),
                Enumerable.Range(start, 3).Where(k => k != t).ToArray());
        return best;
    }

    /// <summary>Points this discard can be expected to lose at once; the discarder pays double.</summary>
    static double Danger(MahjongGame g, int seat, int k, int[] visible)
    {
        double sum = 0;
        for (int s = 0; s < 4; s++)
            if (s != seat) sum += MjThinker.WinsOn(k, g.Players[s].Melds, g.Players[s].Discards, visible[k], g.Players[s].Discards.Count);
        return sum * 2 * Scoring.BasePoints(Math.Max(3, g.Settings.MinFaan)) * 1.5;
    }

    sealed class Thinker(MahjongGame g, int seat, int[] visible) : MjThinker(visible, g.WallCount / 4.0, g.Settings.MinFaan >= 3 ? 0.08 : 0.18)
    {
        /// <summary>Winning also means that nobody else wins.</summary>
        const double WinBonus = 6;
        readonly int _min = g.Settings.MinFaan;

        protected override (double, double) Odds(double rounds) => (Math.Min(0.6, 0.2 + 0.022 * rounds), Math.Min(0.6, 0.25 + 0.02 * rounds));

        protected override int Shanten(int[] counts, int meldCount) => HandAnalyzer.Shanten(counts, meldCount);

        protected override (double, double) Worth(int[] counts, IReadOnlyList<Meld> melds, int winTile)
        {
            int Points(bool self)
            {
                var r = Scoring.Evaluate(new WinContext
                {
                    Concealed = counts, Melds = melds, WinTile = winTile, SelfDrawn = self,
                    SeatWind = g.SeatWind(seat), PrevailingWind = g.PrevailingWind, LimitFaan = g.Settings.LimitFaan,
                });
                return r is null || (r.Total < _min && !r.IsLimit) ? 0 : Scoring.BasePoints(r.Total);
            }
            int discard = Points(false), self = Points(true);
            return (discard > 0 ? 2 * discard + WinBonus : 0, self > 0 ? 3 * self + WinBonus : 0);
        }

        int HonourFaan(int k) => (Tiles.IsDragon(k) ? 1 : 0) + (k == Tiles.WindTile(g.SeatWind(seat)) ? 1 : 0)
            + (k == Tiles.WindTile(g.PrevailingWind) ? 1 : 0);

        /// <summary>Average points for a hand with these faan for certain and these pairs that may add more.</summary>
        double Pay(int faan, List<int> maybe, int i = 0)
        {
            if (i == maybe.Count || i == 3) return faan < _min ? 0 : WinBonus + 2.3 * Scoring.BasePoints(Math.Min(faan, g.Settings.LimitFaan));
            return 0.5 * Pay(faan, maybe, i + 1) + 0.5 * Pay(faan + maybe[i], maybe, i + 1);
        }

        protected override double Outlook(int[] counts, IReadOnlyList<Meld> melds, int steps)
        {
            int honours = 0;
            var maybe = new List<int>();
            foreach (var m in melds) if (m.IsPungLike) honours += HonourFaan(m.Tile);
            for (int k = Tiles.East; k < Tiles.KindCount; k++)
                if (HonourFaan(k) is int f and > 0)
                    if (counts[k] >= 3) honours += f;
                    else if (counts[k] == 2 && Left(k) > 0) maybe.Add(f);
            bool concealed = melds.All(m => m.Concealed);
            bool chowed = melds.Any(m => m.Type == MeldType.Chow);
            double best = 0, rest = 0;
            void Plan(double v) { if (v > best) { rest += best; best = v; } else rest += v; }

            // Any hand, relying on honour pungs (and on being concealed) for its faan.
            double any = steps <= 1 ? 0 : Chance(steps, Speed(Acceptance(counts, steps, c => Shanten(c, melds.Count)), steps));
            Plan(any * Pay(honours + (concealed ? 1 : 0), maybe));
            if (concealed && honours + 3 >= _min && honours + 1 < _min) Plan(any * 0.3 * Pay(Math.Max(_min, honours + 3), []));

            // One suit, with or without honours.
            var meldSuits = melds.Where(m => Tiles.IsSuited(m.Tile)).Select(m => m.Tile / 9).Distinct().ToList();
            for (int s = 0; s < 3; s++)
            {
                if (meldSuits.Any(x => x != s)) continue;
                int suit = s;
                var only = Only(counts, k => k / 9 == suit || Tiles.IsHonor(k));
                int mixed = HandAnalyzer.Shanten(only, melds.Count);
                if (mixed > 5 || (steps <= 1 && mixed <= steps)) continue;
                double speed = mixed <= 3 ? Speed(Acceptance(only, mixed, c => HandAnalyzer.Shanten(c, melds.Count)), mixed) : 0.9;
                Plan(Chance(mixed, speed, 0.5) * Pay(3 + honours, maybe));
                if (melds.All(m => Tiles.IsSuited(m.Tile)))
                {
                    for (int k = Tiles.East; k < Tiles.KindCount; k++) only[k] = 0;
                    int pure = HandAnalyzer.Shanten(only, melds.Count);
                    if (pure <= 4 && (steps > 1 || pure > steps)) Plan(Chance(pure, 0.9, 0.6) * Pay(7, []));
                }
            }

            if (!chowed)
            {
                int pungs = PungShanten(counts, melds.Count, 4);
                if (pungs <= 4 && (steps > 1 || pungs > steps)) Plan(Chance(pungs, 1, 0.65) * Pay(3 + honours, maybe));
            }
            return best + 0.2 * rest;
        }

        static int[] Only(int[] counts, Func<int, bool> keep)
        {
            var c = new int[Tiles.KindCount];
            for (int k = 0; k < c.Length; k++) if (counts[k] > 0 && keep(k)) c[k] = counts[k];
            return c;
        }
    }

    static MjAction DecideClaim(MahjongGame g, int seat, ClaimOptions o)
    {
        if (o.Win) return new MjAction(MjActionType.Win);
        if (g.Phase == MjPhase.RobKong) return new MjAction(MjActionType.Pass);

        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        int t = o.Tile;
        int current = HandAnalyzer.Shanten(counts, p.Melds.Count);
        var plan = PickPlan(p, counts, out int flushSuit);
        bool valuable = IsValuableHonor(g, seat, t);
        bool fitsPlan = plan switch
        {
            Plan.Flush => Tiles.IsHonor(t) || t / 9 == flushSuit,
            Plan.Pungs => true,
            _ => false,
        };
        bool anyFaanRule = g.Settings.MinFaan == 0;

        if (o.Pung || o.Kong)
        {
            counts[t] -= 2;
            int after = BestAfterDiscard(counts, p.Melds.Count + 1);
            counts[t] += 2;
            bool improves = after < current;
            if (valuable || (fitsPlan && after <= current) || (anyFaanRule && improves))
            {
                if (o.Kong && plan == Plan.Pungs) return new MjAction(MjActionType.Kong);
                return new MjAction(MjActionType.Pung);
            }
        }

        if (o.Chows.Count > 0 && plan != Plan.Pungs && (anyFaanRule || (plan == Plan.Flush && t / 9 == flushSuit)))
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

    static bool IsValuableHonor(MahjongGame g, int seat, int t) =>
        Tiles.IsDragon(t) || t == Tiles.WindTile(g.SeatWind(seat)) || t == Tiles.WindTile(g.PrevailingWind);

    static Plan PickPlan(MjPlayer p, int[] counts, out int flushSuit)
    {
        var perSuit = new int[3];
        int honors = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (Tiles.IsSuited(k)) perSuit[k / 9] += counts[k];
            else honors += counts[k];
        }
        var meldSuits = new HashSet<int>();
        bool hasChowMeld = false;
        foreach (var m in p.Melds)
        {
            if (Tiles.IsSuited(m.Tile))
            {
                perSuit[m.Tile / 9] += 3;
                meldSuits.Add(m.Tile / 9);
            }
            else honors += 3;
            if (m.Type == MeldType.Chow) hasChowMeld = true;
        }
        flushSuit = Array.IndexOf(perSuit, perSuit.Max());
        int fs = flushSuit;
        bool meldsFit = meldSuits.All(s => s == fs);
        if (meldsFit && perSuit[flushSuit] + honors >= 9) return Plan.Flush;

        int pairs = counts.Count(c => c >= 2) + p.Melds.Count(m => m.IsPungLike);
        if (!hasChowMeld && pairs >= 4) return Plan.Pungs;
        return Plan.Open;
    }

    static int BestAfterDiscard(int[] counts, int meldCount)
    {
        int best = int.MaxValue;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            counts[k]--;
            best = Math.Min(best, HandAnalyzer.Shanten(counts, meldCount));
            counts[k]++;
        }
        return best == int.MaxValue ? HandAnalyzer.Shanten(counts, meldCount) : best;
    }

    static int ChooseDiscard(MahjongGame g, int seat)
    {
        var p = g.Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        int meldCount = p.Melds.Count;
        var visible = VisibleCounts(g, seat, counts);
        var plan = PickPlan(p, counts, out int flushSuit);

        int bestTile = p.Hand[^1];
        double bestValue = double.MinValue;
        var shanten = new int[Tiles.KindCount];
        int minShanten = int.MaxValue;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            counts[k]--;
            shanten[k] = HandAnalyzer.Shanten(counts, meldCount);
            counts[k]++;
            minShanten = Math.Min(minShanten, shanten[k]);
        }

        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            double value = -1000 * shanten[k];
            counts[k]--;
            if (shanten[k] <= minShanten + 1)
                value += 8 * Acceptance(counts, meldCount, visible, shanten[k]);
            counts[k]++;

            if (plan == Plan.Flush && Tiles.IsSuited(k) && k / 9 != flushSuit)
                value += minShanten >= 2 ? 1400 : 700;
            if (plan == Plan.Flush && (Tiles.IsHonor(k) || k / 9 == flushSuit))
                value -= 60;
            if (Tiles.IsHonor(k))
            {
                bool valuable = IsValuableHonor(g, seat, k);
                if (valuable && counts[k] >= 2) value -= 400;
                else if (valuable) value -= 30 - 10 * visible[k];
                else if (counts[k] == 1) value += 40 + 10 * visible[k];
            }
            else if (Tiles.IsTerminal(k) && counts[k] == 1) value += 15;
            if (plan == Plan.Pungs && counts[k] >= 2) value -= 300;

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
            if (HandAnalyzer.Shanten(counts, meldCount) < current) total += 4 - visible[k];
            counts[k]--;
        }
        return total;
    }

    static bool IsRelevant(int[] counts, int k)
    {
        if (counts[k] > 0) return true;
        if (Tiles.IsHonor(k)) return false;
        for (int d = -2; d <= 2; d++)
        {
            int n = k + d;
            if (d != 0 && n >= 0 && n < 27 && Tiles.SameSuit(n, k) && counts[n] > 0) return true;
        }
        return false;
    }

    static int[] VisibleCounts(MahjongGame g, int seat, int[] own)
    {
        var v = (int[])own.Clone();
        for (int s = 0; s < 4; s++)
        {
            var p = g.Players[s];
            foreach (var d in p.Discards) if (!d.Claimed) v[d.Tile]++;
            foreach (var m in p.Melds) foreach (var t in m.TilesInMeld) v[t]++;
        }
        for (int k = 0; k < v.Length; k++) v[k] = Math.Min(v[k], 4);
        return v;
    }
}
