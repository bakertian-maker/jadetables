using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Riichi;

public enum RcLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Riichi.
/// <list type="bullet">
/// <item><b>Beginner</b> discards toward a ready hand by shanten alone, riichis whenever it can, only
/// calls dragons and its own winds, and never defends.</item>
/// <item><b>Medium</b> also counts how many tiles would improve its hand (ukeire), keeps dora and red
/// fives, calls for a quick hand only when it already has a yaku, and folds with safe tiles when someone
/// is in riichi and it is still two or more tiles from ready.</item>
/// <item><b>Difficult</b> reads safety more finely (tiles already passed, suji, honours that are out,
/// walls), weighs its hand's value against the danger before pushing, and stays quiet (dama) with a
/// hand that is already worth a lot.</item>
/// </list>
/// It only looks at its own hand and what is on the table.
/// </summary>
public static class RcBot
{
    public static RcAction Decide(RcGame g, int seat, RcLevel level = RcLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        if (g.Phase is MjPhase.Claim or MjPhase.RobKong)
            return g.GetClaimOptions(seat) is { } c ? Claim(g, seat, c, level) : new RcAction(RcActionType.Pass);
        if (g.Phase != MjPhase.Turn || g.CurrentSeat != seat) return new RcAction(RcActionType.Ready);
        return Turn(g, seat, level, rng);
    }

    /// <summary>The discard the computer suggests (Difficult), as a tile id.</summary>
    public static int? SuggestDiscard(RcGame g, int seat) =>
        g.Phase == MjPhase.Turn && g.CurrentSeat == seat ? ChooseDiscard(g, seat, RcLevel.Difficult, Random.Shared) : null;

    // ------------------------------------------------------------------ turn

    static RcAction Turn(RcGame g, int seat, RcLevel level, Random rng)
    {
        var p = g.Players[seat];
        var opts = g.GetTurnOptions(seat)!;
        if (opts.CanTsumo) return new RcAction(RcActionType.Tsumo);
        if (opts.CanAbandon && level != RcLevel.Beginner)
        {
            int orphans = Enumerable.Range(0, Tiles.KindCount).Count(k => Tiles.IsTerminalOrHonor(k) && p.Hand.Any(t => RcTiles.Kind(t) == k));
            if (orphans < 11) return new RcAction(RcActionType.NineTerminals);
        }
        if (opts.MustDiscardDrawn)
        {
            if (opts.ConcealedKongs.Count > 0) return new RcAction(RcActionType.ConcealedKong, opts.ConcealedKongs[0]);
            return new RcAction(RcActionType.Discard, g.DrawnTile!.Value);
        }
        // Kans: concealed ones always (more dora, same hand); added ones unless someone is in riichi.
        if (opts.ConcealedKongs.Count > 0 && !Folding(g, seat, level)) return new RcAction(RcActionType.ConcealedKong, opts.ConcealedKongs[0]);
        if (opts.AddKongs.Count > 0 && level != RcLevel.Beginner && !AnyoneInRiichi(g, seat)) return new RcAction(RcActionType.AddKong, opts.AddKongs[0]);

        int discard = ChooseDiscard(g, seat, level, rng);
        if (opts.RiichiDiscards.Any(r => RcTiles.Kind(r) == RcTiles.Kind(discard)) && WantsRiichi(g, seat, discard, level))
            return new RcAction(RcActionType.Riichi, discard);
        return new RcAction(RcActionType.Discard, discard);
    }

    static bool AnyoneInRiichi(RcGame g, int seat) => Enumerable.Range(0, 4).Any(s => s != seat && g.Players[s].Riichi);

    /// <summary>Should this hand give up on winning and play safe?</summary>
    static bool Folding(RcGame g, int seat, RcLevel level)
    {
        if (level == RcLevel.Beginner || !AnyoneInRiichi(g, seat)) return false;
        var p = g.Players[seat];
        int shanten = RcHand.Shanten(RcTiles.KindCounts(p.Hand), p.Melds.Count);
        if (level == RcLevel.Medium) return shanten >= 2;
        // Difficult: push a ready hand, fold a far one; one away, fold a cheap hand late in the hand.
        if (shanten <= 0) return false;
        if (shanten >= 2) return true;
        return HandValue(g, seat) < 2 && g.WallCount < 35;
    }

    /// <summary>A rough count of han the hand already carries: dora, red fives and value triplets.</summary>
    static int HandValue(RcGame g, int seat)
    {
        var p = g.Players[seat];
        var ids = p.Hand.Concat(p.Melds.SelectMany(m => m.Tiles)).ToList();
        var dora = g.DoraIndicators.Select(i => RcTiles.DoraFrom(RcTiles.Kind(i))).ToList();
        int value = dora.Sum(d => ids.Count(t => RcTiles.Kind(t) == d)) + ids.Count(RcTiles.IsRed);
        var counts = RcTiles.KindCounts(ids);
        foreach (var k in ValueKinds(g, seat)) if (counts[k] >= 3) value++;
        return value;
    }

    static IEnumerable<int> ValueKinds(RcGame g, int seat) =>
        new[] { Tiles.Red, Tiles.Green, Tiles.White, Tiles.WindTile(g.SeatWind(seat)), Tiles.WindTile(g.RoundWind) }.Distinct();

    static bool WantsRiichi(RcGame g, int seat, int discard, RcLevel level)
    {
        if (level == RcLevel.Beginner) return true;
        var p = g.Players[seat];
        var hand = p.Hand.ToList();
        hand.Remove(discard);
        var waits = RcHand.Waits(RcTiles.KindCounts(hand), p.Melds);
        int live = waits.Sum(k => 4 - Visible(g, seat, k, hand));
        if (live == 0) return false;
        if (level == RcLevel.Medium) return true;
        // Difficult: a hand already worth a lot stays quiet so it gets paid; a weak or bad wait riichis.
        if (live >= 4 && HandValue(g, seat) >= 6 && HasYakuWithoutRiichi(g, seat, hand, waits)) return false;
        return g.WallCount >= 8 || live >= 3;
    }

    static bool HasYakuWithoutRiichi(RcGame g, int seat, List<int> hand, List<int> waits)
    {
        var p = g.Players[seat];
        var counts = RcTiles.KindCounts(hand);
        foreach (var k in waits)
        {
            counts[k]++;
            var score = RcScoring.Evaluate(new RcWinContext { Concealed = counts, Melds = p.Melds, WinKind = k, SeatWind = g.SeatWind(seat), RoundWind = g.RoundWind });
            counts[k]--;
            if (score is null) return false;
        }
        return true;
    }

    /// <summary>Copies of a kind this player can see: their hand, every discard and every meld.</summary>
    static int Visible(RcGame g, int seat, int kind, IEnumerable<int>? hand = null)
    {
        int n = (hand ?? g.Players[seat].Hand).Count(t => RcTiles.Kind(t) == kind);
        foreach (var q in g.Players)
        {
            n += q.Discards.Count(d => !d.Claimed && RcTiles.Kind(d.Tile) == kind);
            n += q.Melds.Sum(m => m.Tiles.Count(t => RcTiles.Kind(t) == kind));
        }
        n += g.DoraIndicators.Count(i => RcTiles.Kind(i) == kind);
        return Math.Min(4, n);
    }

    static int ChooseDiscard(RcGame g, int seat, RcLevel level, Random rng)
    {
        var p = g.Players[seat];
        var candidates = p.Hand.Where(t => !p.Forbidden.Contains(RcTiles.Kind(t))).DistinctBy(RcTiles.Kind).ToList();
        if (candidates.Count == 0) candidates = p.Hand.DistinctBy(RcTiles.Kind).ToList();
        // Discard a plain copy before a red five.
        int Pick(int kind) => p.Hand.Where(t => RcTiles.Kind(t) == kind).OrderBy(RcTiles.IsRed).First();

        if (Folding(g, seat, level))
            return Pick(RcTiles.Kind(candidates.MaxBy(t => Safety(g, seat, RcTiles.Kind(t), level))));

        var counts = RcTiles.KindCounts(p.Hand);
        var dora = g.DoraIndicators.Select(i => RcTiles.DoraFrom(RcTiles.Kind(i))).ToHashSet();
        double best = double.MaxValue;
        int bestKind = RcTiles.Kind(candidates[0]);
        foreach (var t in candidates)
        {
            int k = RcTiles.Kind(t);
            counts[k]--;
            int shanten = RcHand.Shanten(counts, p.Melds.Count);
            double score = shanten * 1000;
            if (level == RcLevel.Beginner)
                score += rng.NextDouble() * 5 + (Tiles.IsTerminalOrHonor(k) ? -2 : 0);
            else
            {
                score -= Ukeire(g, seat, counts, shanten) * 10;
                if (dora.Contains(k)) score += 25;
                if (p.Hand.Any(h => RcTiles.Kind(h) == k && RcTiles.IsRed(h)) && counts[k] == 0) score += 20;
                if (ValueKinds(g, seat).Contains(k) && counts[k] >= 1) score += 15;   // keep a value pair
                if (!p.IsClosed && !OpenHandHasYaku(g, seat, counts)) score += 200;   // don't throw away the hand's only yaku
                if (level == RcLevel.Difficult && AnyoneInRiichi(g, seat)) score -= Safety(g, seat, k, level) * 0.5;   // pushing: safety only breaks near-ties
            }
            counts[k]++;
            if (score < best) { best = score; bestKind = k; }
        }
        return Pick(bestKind);
    }

    /// <summary>Tiles still unseen that would lower the shanten.</summary>
    static int Ukeire(RcGame g, int seat, int[] counts, int shanten)
    {
        var p = g.Players[seat];
        int total = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] >= 4) continue;
            counts[k]++;
            if (RcHand.Shanten(counts, p.Melds.Count) < shanten) total += 4 - Visible(g, seat, k);
            counts[k]--;
        }
        return total;
    }

    /// <summary>For an open hand: does it still have a way to a yaku (value triplet, all simples or one suit)?</summary>
    static bool OpenHandHasYaku(RcGame g, int seat, int[] concealed)
    {
        var p = g.Players[seat];
        var value = ValueKinds(g, seat).ToList();
        if (p.Melds.Any(m => m.Type != MeldType.Chow && value.Contains(m.Kind))) return true;
        if (value.Any(k => concealed[k] >= 2)) return true;
        var meldKinds = p.Melds.SelectMany(m => m.Tiles.Select(RcTiles.Kind)).ToList();
        if (meldKinds.All(k => !Tiles.IsTerminalOrHonor(k)) && Enumerable.Range(0, Tiles.KindCount).Where(Tiles.IsTerminalOrHonor).Sum(k => concealed[k]) <= 1)
            return true;
        var suits = meldKinds.Concat(Enumerable.Range(0, Tiles.KindCount).Where(k => concealed[k] > 0)).Where(Tiles.IsSuited).Select(k => k / 9).Distinct().Count();
        return suits <= 1;
    }

    /// <summary>How safe a discard is against players in riichi: higher is safer.</summary>
    static double Safety(RcGame g, int seat, int kind, RcLevel level)
    {
        double worst = 100;
        for (int s = 0; s < 4; s++)
        {
            if (s == seat || !g.Players[s].Riichi) continue;
            var q = g.Players[s];
            // Safe: in their discards, or passed by anyone since their riichi.
            bool genbutsu = q.Discards.Any(d => RcTiles.Kind(d.Tile) == kind)
                || Enumerable.Range(0, 4).Any(o => o != s && g.Players[o].Discards.Count > 0 && PassedSinceRiichi(g, o, s, kind));
            double safety;
            if (genbutsu) safety = 100;
            else if (Tiles.IsHonor(kind))
                safety = Visible(g, seat, kind) switch { >= 3 => 95, 2 => 80, 1 => 55, _ => 45 };
            else
            {
                int r = kind % 9, b = kind / 9 * 9;
                bool Passed(int k) => q.Discards.Any(d => RcTiles.Kind(d.Tile) == k);
                // Suji: a 4 is safer if 1 and 7 are out, a 1 if 4 is out, and so on.
                bool low = r < 3 || Passed(kind - 3);
                bool high = r > 5 || Passed(kind + 3);
                bool suji = r < 3 ? Passed(kind + 3) : r > 5 ? Passed(kind - 3) : low && high;
                safety = suji ? (r is 0 or 8 ? 75 : 65) : (r is 0 or 8 ? 40 : r is 1 or 7 ? 30 : 20);
                if (level == RcLevel.Difficult)
                {
                    // Walls: all four of a neighbour visible means runs through it are impossible.
                    if (r >= 1 && Visible(g, seat, b + r - 1) == 4 && r <= 7 && Visible(g, seat, b + r + 1) == 4) safety += 20;
                    else if ((r <= 1 && Visible(g, seat, kind + 1) == 4) || (r >= 7 && Visible(g, seat, kind - 1) == 4)) safety += 15;
                }
            }
            worst = Math.Min(worst, safety);
        }
        return worst;
    }

    static bool PassedSinceRiichi(RcGame g, int other, int riichiSeat, int kind)
    {
        // Tiles discarded by others after the riichi player's riichi discard that the riichi player didn't take.
        var q = g.Players[riichiSeat];
        int idx = q.Discards.FindIndex(d => d.Riichi);
        if (idx < 0) return false;
        int skip = Math.Min(g.Players[other].Discards.Count, idx + (other < riichiSeat ? 1 : 0));
        return g.Players[other].Discards.Skip(skip).Any(d => RcTiles.Kind(d.Tile) == kind);
    }

    // ------------------------------------------------------------------ claims

    static RcAction Claim(RcGame g, int seat, RcClaimOptions o, RcLevel level)
    {
        if (o.Ron) return new RcAction(RcActionType.Ron);
        var p = g.Players[seat];
        int kind = RcTiles.Kind(o.Tile);
        if (Folding(g, seat, level)) return new RcAction(RcActionType.Pass);
        var counts = RcTiles.KindCounts(p.Hand);
        int before = RcHand.Shanten(counts, p.Melds.Count);
        bool valueTile = ValueKinds(g, seat).Contains(kind);

        if (o.Pon)
        {
            counts[kind] -= 2;
            int after = BestShantenAfterCall(counts, p.Melds.Count + 1);
            bool keepsYaku = valueTile || OpenHandHasYakuAfter(g, seat, counts, kind, -1);
            counts[kind] += 2;
            if (valueTile && after <= before && (level != RcLevel.Beginner || before >= 1)) return new RcAction(RcActionType.Pon);
            if (level != RcLevel.Beginner && keepsYaku && after < before && (!p.IsClosed || before >= 2)) return new RcAction(RcActionType.Pon);
        }
        if (level != RcLevel.Beginner)
            foreach (var start in o.Chis)
            {
                for (int k = start; k < start + 3; k++) if (k != kind) counts[k]--;
                int after = BestShantenAfterCall(counts, p.Melds.Count + 1);
                bool keepsYaku = OpenHandHasYakuAfter(g, seat, counts, kind, start);
                for (int k = start; k < start + 3; k++) if (k != kind) counts[k]++;
                if (keepsYaku && after < before && (!p.IsClosed || before >= 2)) return new RcAction(RcActionType.Chi, start);
            }
        return new RcAction(RcActionType.Pass);
    }

    /// <summary>Shanten after a call, once the best tile is discarded.</summary>
    static int BestShantenAfterCall(int[] counts, int meldCount)
    {
        int best = int.MaxValue;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            if (counts[k] == 0) continue;
            counts[k]--;
            best = Math.Min(best, HandAnalyzer.Shanten(counts, meldCount));
            counts[k]++;
        }
        return best;
    }

    static bool OpenHandHasYakuAfter(RcGame g, int seat, int[] concealed, int kind, int chiStart)
    {
        var p = g.Players[seat];
        var meld = chiStart >= 0
            ? new RcMeld(MeldType.Chow, chiStart, Enumerable.Range(chiStart, 3).Select(k => k * 4).ToList(), false)
            : new RcMeld(MeldType.Pung, kind, [kind * 4, kind * 4, kind * 4], false);
        var value = ValueKinds(g, seat).ToList();
        var melds = p.Melds.Append(meld).ToList();
        if (melds.Any(m => m.Type != MeldType.Chow && value.Contains(m.Kind))) return true;
        if (value.Any(k => concealed[k] >= 2)) return true;
        var meldKinds = melds.SelectMany(m => m.Tiles.Select(RcTiles.Kind)).ToList();
        if (meldKinds.All(k => !Tiles.IsTerminalOrHonor(k)) && Enumerable.Range(0, Tiles.KindCount).Where(Tiles.IsTerminalOrHonor).Sum(k => concealed[k]) <= 1)
            return true;
        int suits = meldKinds.Concat(Enumerable.Range(0, Tiles.KindCount).Where(k => concealed[k] > 0)).Where(Tiles.IsSuited).Select(k => k / 9).Distinct().Count();
        return suits <= 1 && concealed.Where((n, k) => Tiles.IsSuited(k)).Sum() >= 6;
    }
}
