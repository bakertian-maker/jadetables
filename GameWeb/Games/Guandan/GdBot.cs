namespace GameWeb.Games.Guandan;

public enum GdLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Guandan.
/// <list type="bullet">
/// <item><b>Beginner</b> leads its lowest single or pair, beats whatever it can (its partner too, now
/// and then), uses bombs freely and sometimes passes for no reason.</item>
/// <item><b>Medium</b> plans its hand: it works out how few plays it needs to go out (bombs count as
/// assets), leads and answers with the plays that keep that number down, leaves its partner's tricks
/// alone, and saves bombs for when an opponent is close to going out.</item>
/// <item><b>Difficult</b> also counts the cards still out: it knows which of its plays nobody can beat
/// without a bomb and uses them to keep the lead on the way out, feeds a partner who is about to go
/// out, and stops an opponent with a few cards left at any cost.</item>
/// </list>
/// It never looks at other players' cards: only its own hand, the cards played and how many each holds.
/// </summary>
public static class GdBot
{
    public static GdAction Decide(GdGame g, int seat, GdLevel level = GdLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        return g.Phase switch
        {
            GdPhase.Tribute => g.PendingReturn(seat) is null ? new GdAction(GdActionType.Ready) : new GdAction(GdActionType.ReturnTribute, [ChooseReturn(g, seat)]),
            GdPhase.Playing => Play(g, seat, level, rng),
            _ => new GdAction(GdActionType.Ready),
        };
    }

    /// <summary>The play the bot would make; used for the hint button. Null means pass.</summary>
    public static GdCombo? Suggest(GdGame g, int seat) => Decide(g, seat, GdLevel.Difficult) is { Type: GdActionType.Play, Cards: { } c }
        ? GdCombos.Read(c, g.Level, g.LastCombo) : null;

    static int ChooseReturn(GdGame g, int seat)
    {
        var hand = g.Hands[seat];
        return g.ReturnChoices(seat)
            .OrderBy(c => Cost(hand.Where(x => x != c).ToList(), g.Level))
            .ThenBy(c => GdCards.Order(GdCards.Value(c), g.Level))
            .First();
    }

    // ------------------------------------------------------------------ planning

    /// <summary>
    /// Roughly how many plays this hand needs to go out: each play counts 1, a bomb only 0.6 (it can
    /// take a trick when needed), and lone jokers 0.7 (they usually win their trick).
    /// </summary>
    public static double Cost(IReadOnlyList<int> hand, int level)
    {
        var counts = new int[13];
        int wilds = 0, small = 0, big = 0;
        foreach (var c in hand)
        {
            if (GdCards.IsWild(c, level)) { wilds++; continue; }
            int v = GdCards.Value(c);
            if (v == GdCards.SmallJoker) small++;
            else if (v == GdCards.BigJoker) big++;
            else counts[v - 2]++;
        }
        double jokers = small == 2 && big == 2 ? 0.6 : (small == 2 ? 1 : small * 0.7) + (big == 2 ? 1 : big * 0.7);
        var memo = new Dictionary<ulong, double>();
        return jokers + Plan(counts, wilds, memo);
    }

    static ulong Key(int[] counts, int wilds)
    {
        ulong k = (ulong)wilds;
        foreach (var n in counts) k = k * 16 + (ulong)n;
        return k;
    }

    static double Plan(int[] counts, int wilds, Dictionary<ulong, double> memo)
    {
        int i = Array.FindIndex(counts, n => n > 0);
        if (i < 0) return wilds > 0 ? 1 : 0;
        ulong key = Key(counts, wilds);
        if (memo.TryGetValue(key, out var cached)) return cached;

        double best = double.MaxValue;
        int have = counts[i];

        // n of a kind (single, pair, triple, bomb), with or without wild cards.
        for (int k = 1; k <= have; k++)
            for (int w = 0; w <= wilds; w++)
            {
                int size = k + w;
                if (w > 0 && size <= 1) continue;
                counts[i] -= k;
                double cost = (size >= 4 ? 0.6 : 1) + Plan(counts, wilds - w, memo);
                // Full house: this triple with a pair, or this pair under a triple.
                if (size is 2 or 3)
                {
                    int other = 5 - size;
                    for (int j = 0; j < 13; j++)
                    {
                        if (j == i || counts[j] == 0) continue;
                        int take = Math.Min(counts[j], other);
                        int need = other - take;
                        if (need + w > wilds) continue;
                        counts[j] -= take;
                        cost = Math.Min(cost, 1 + Plan(counts, wilds - w - need, memo));
                        counts[j] += take;
                    }
                }
                counts[i] += k;
                best = Math.Min(best, cost);
            }

        // Runs that start here (lower values are all gone, so only wild cards could fill them).
        foreach (var (length, each) in new[] { (5, 1), (3, 2), (2, 3) })
        {
            for (int start = 0; start <= i && start + length <= 13; start++)
            {
                if (start < i - length + 1) continue;
                int need = 0;
                var take = new int[length];
                for (int p = 0; p < length; p++)
                {
                    int idx = start + p;
                    take[p] = Math.Min(counts[idx], each);
                    need += each - take[p];
                }
                if (need > wilds || take[i - start] == 0) continue;
                for (int p = 0; p < length; p++) counts[start + p] -= take[p];
                best = Math.Min(best, 1 + Plan(counts, wilds - need, memo));
                for (int p = 0; p < length; p++) counts[start + p] += take[p];
            }
        }
        // A-2-3-4-5 and similar: an ace played low with the 2s.
        if (i == 0 && counts[12] > 0)
        {
            foreach (var (length, each) in new[] { (5, 1), (3, 2), (2, 3) })
            {
                var idxs = new[] { 12 }.Concat(Enumerable.Range(0, length - 1)).ToArray();
                int need = 0;
                var take = new int[length];
                for (int p = 0; p < length; p++)
                {
                    take[p] = Math.Min(counts[idxs[p]], each);
                    need += each - take[p];
                }
                if (need > wilds || take[1] == 0) continue;
                for (int p = 0; p < length; p++) counts[idxs[p]] -= take[p];
                best = Math.Min(best, 1 + Plan(counts, wilds - need, memo));
                for (int p = 0; p < length; p++) counts[idxs[p]] += take[p];
            }
        }

        memo[key] = best;
        return best;
    }

    // ------------------------------------------------------------------ playing

    static List<int> Without(IReadOnlyList<int> hand, IReadOnlyList<int> cards)
    {
        var rest = hand.ToList();
        foreach (var c in cards) rest.Remove(c);
        return rest;
    }

    static int Wilds(GdCombo c, int level) => c.Cards.Count(x => GdCards.IsWild(x, level));

    static bool IsPartner(int a, int b) => a != b && GdGame.TeamOf(a) == GdGame.TeamOf(b);

    /// <summary>The fewest cards any opponent still holding cards has.</summary>
    static int OpponentLow(GdGame g, int seat) =>
        Enumerable.Range(0, GdGame.Players).Where(s => GdGame.TeamOf(s) != GdGame.TeamOf(seat) && g.Hands[s].Count > 0)
            .Select(s => g.Hands[s].Count).DefaultIfEmpty(99).Min();

    static GdAction Play(GdGame g, int seat, GdLevel level, Random rng)
    {
        var hand = g.Hands[seat];
        var combo = g.LastCombo is null
            ? Lead(g, seat, hand, level, rng)
            : Follow(g, seat, hand, g.LastCombo, level, rng);
        return combo is null ? new GdAction(GdActionType.Pass) : new GdAction(GdActionType.Play, combo.Cards);
    }

    static GdCombo Lead(GdGame g, int seat, List<int> hand, GdLevel level, Random rng)
    {
        int lv = g.Level;
        var plays = GdCombos.Plays(hand, lv);
        var all = plays.FirstOrDefault(p => p.Cards.Count == hand.Count);
        if (all is not null) return all;

        if (level == GdLevel.Beginner)
        {
            var simple = plays.Where(p => !p.IsBomb && p.Kind is GdKind.Single or GdKind.Pair && Wilds(p, lv) == 0).ToList();
            if (simple.Count > 0 && rng.NextDouble() < 0.75) return simple[0];
            return plays.FirstOrDefault(p => !p.IsBomb) ?? plays[0];
        }

        int partner = GdGame.PartnerOf(seat);
        int partnerCards = g.Hands[partner].Count;
        int oppLow = OpponentLow(g, seat);
        // Difficult: the plays the unseen cards could make (bombs aside), to spot plays nobody can beat.
        var unseenPlays = level == GdLevel.Difficult && Cost(hand, lv) <= 4
            ? GdCombos.Plays(Unseen(g, seat), lv).Where(c => !c.IsBomb).ToList()
            : null;

        // Difficult: a partner with one or two cards left gets a low single or pair to finish on.
        if (level == GdLevel.Difficult && partnerCards is 1 or 2 && oppLow > 2)
        {
            var feed = plays.Where(p => !p.IsBomb && Wilds(p, lv) == 0 && p.Cards.Count == partnerCards)
                .OrderBy(p => p.Rank).FirstOrDefault();
            if (feed is not null) return feed;
        }

        double baseCost = Cost(hand, lv);
        GdCombo best = plays[0];
        double bestScore = double.MaxValue;
        foreach (var p in plays)
        {
            var after = Without(hand, p.Cards);
            double score = Cost(after, lv) + 0.04 * p.Rank - 0.05 * p.Cards.Count;
            score += 0.35 * Wilds(p, lv);
            if (p.IsBomb) score += 2.5;
            if (p.Rank >= GdCards.LevelOrder && !p.IsBomb) score += 0.6;   // keep jokers and level cards for control
            // An opponent nearly out: don't lead what they can match with their last cards.
            if (oppLow <= 3 && p.Cards.Count <= oppLow && p.Kind is GdKind.Single or GdKind.Pair or GdKind.Triple)
                score += 1.5 - 0.05 * p.Rank;
            // Difficult: a play nobody can beat without a bomb keeps the lead.
            if (unseenPlays is not null && !p.IsBomb && !unseenPlays.Any(u => GdCombos.Beats(u, p))) score -= 0.8;
            if (score < bestScore) { bestScore = score; best = p; }
        }
        return best;
    }

    static GdCombo? Follow(GdGame g, int seat, List<int> hand, GdCombo last, GdLevel level, Random rng)
    {
        int lv = g.Level;
        var options = GdCombos.Beating(hand, lv, last);
        if (options.Count == 0) return null;
        var finishing = options.FirstOrDefault(o => o.Cards.Count == hand.Count);
        if (finishing is not null) return finishing;

        bool partnerWinning = IsPartner(g.LastSeat, seat);
        if (level == GdLevel.Beginner)
        {
            if (rng.NextDouble() < 0.15) return null;
            if (partnerWinning && rng.NextDouble() < 0.6) return null;
            return options[0];
        }

        int oppLow = OpponentLow(g, seat);
        int lastCards = g.Hands[g.LastSeat].Count;
        if (partnerWinning)
        {
            // Leave the partner's trick alone, unless it is weak and an opponent is about to go out.
            if (oppLow > 3 || last.Rank >= 13 || last.IsBomb) return null;
        }

        // Difficult: an opponent who just played and is almost out must be stopped.
        bool urgent = !partnerWinning && (lastCards <= (level == GdLevel.Difficult ? 5 : 3) || oppLow <= 2);

        double baseCost = Cost(hand, lv);
        GdCombo? best = null;
        double bestScore = double.MaxValue;
        foreach (var o in options)
        {
            double after = Cost(Without(hand, o.Cards), lv);
            double change = after - baseCost + 1;   // 0 or less: this play was part of the plan anyway
            double score = change + 0.02 * o.Rank + 0.3 * Wilds(o, lv);
            if (o.IsBomb) score += urgent ? 0.3 : 1.6;
            if (!o.IsBomb && o.Rank >= GdCards.LevelOrder && last.Rank < 11 && hand.Count > 10 && !urgent) score += 0.8;
            if (score < bestScore) { bestScore = score; best = o; }
        }
        if (best is null) return null;

        // Pass when the cheapest answer costs too much, unless it is urgent.
        double limit = urgent ? 2.5 : best.IsBomb ? (oppLow <= 6 || baseCost <= 3 ? 1.2 : 0.4) : 0.8;
        if (partnerWinning) limit = Math.Min(limit, 0.3);
        return bestScore <= limit ? best : null;
    }

    /// <summary>Cards this seat hasn't seen: not in its hand and not yet played.</summary>
    static List<int> Unseen(GdGame g, int seat)
    {
        var seen = new HashSet<int>(g.Hands[seat]);
        seen.UnionWith(g.Played);
        return Enumerable.Range(0, GdCards.Count).Where(c => !seen.Contains(c)).ToList();
    }
}
