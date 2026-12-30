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
/// out, and stops an opponent with a few cards left at any cost. It then
/// plays its best few choices to the end on many random deals of the cards it can't see (<see cref="GdExpert"/>).</item>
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

    static int ChooseReturn(GdGame g, int seat)
    {
        var hand = g.Hands[seat];
        var memo = new Dictionary<ulong, double>();
        return g.ReturnChoices(seat)
            .OrderBy(c => Cost(hand.Where(x => x != c).ToList(), g.Level, memo))
            .ThenBy(c => GdCards.Order(GdCards.Value(c), g.Level))
            .First();
    }

    // ------------------------------------------------------------------ planning

    /// <summary>
    /// Roughly how many plays this hand needs to go out: each play counts 1, a bomb only 0.6 (it can
    /// take a trick when needed), and lone jokers 0.7 (they usually win their trick).
    /// </summary>
    /// <param name="memo">What has been worked out already. Share it between calls while deciding one play: what is left
    /// after each option is mostly the same cards, and working them out afresh each time takes many times as long.</param>
    public static double Cost(IReadOnlyList<int> hand, int level, Dictionary<ulong, double>? memo = null)
    {
        ulong counts = 0;
        int wilds = 0, small = 0, big = 0;
        foreach (var c in hand)
        {
            if (GdCards.IsWild(c, level)) { wilds++; continue; }
            int v = GdCards.Value(c);
            if (v == GdCards.SmallJoker) small++;
            else if (v == GdCards.BigJoker) big++;
            else counts += 1UL << ((v - 2) * 4);
        }
        double jokers = small == 2 && big == 2 ? 0.6 : (small == 2 ? 1 : small * 0.7) + (big == 2 ? 1 : big * 0.7);
        return jokers + Plan(counts, wilds, 0, memo ?? []);
    }

    /// <summary>The shapes of a run: how many values in a row, and how many cards of each.</summary>
    static readonly (int Length, int Each)[] RunShapes = [(5, 1), (3, 2), (2, 3)];

    /// <param name="counts">Cards of each value, four bits each: the 2s lowest, the aces highest.</param>
    /// <param name="spare">Threes less pairs so far. A three and a pair go together as a full house, so a pair costs
    /// nothing at first, and each one left without a three costs 1 at the end.</param>
    static double Plan(ulong counts, int wilds, int spare, Dictionary<ulong, double> memo)
    {
        if (counts == 0) return (wilds > 0 ? 1 : 0) + Math.Max(0, -spare);
        ulong key = counts | (ulong)wilds << 52 | (ulong)(spare + 16) << 54;
        if (memo.TryGetValue(key, out var cached)) return cached;

        int Held(int v) => (int)(counts >> (v * 4) & 15);
        // The lowest value has to go in some play.
        int low = System.Numerics.BitOperations.TrailingZeroCount(counts) / 4;
        double best = double.MaxValue;

        // Some of a kind (single, pair, triple, bomb), with or without wild cards.
        for (int k = 1; k <= Held(low); k++)
            for (int w = 0; w <= wilds; w++)
            {
                ulong rest = counts - ((ulong)k << (low * 4));
                double cost = (k + w) switch
                {
                    1 => 1 + Plan(rest, wilds - w, spare, memo),
                    2 => Plan(rest, wilds - w, spare - 1, memo),
                    3 => 1 + Plan(rest, wilds - w, spare + 1, memo),
                    _ => 0.6 + Plan(rest, wilds - w, spare, memo),
                };
                best = Math.Min(best, cost);
            }

        foreach (var (length, each) in RunShapes)
        {
            // Runs with the lowest value in them; any before it are gone, so only wild cards could fill those.
            // Start -1 is an ace played low, with the 2s.
            for (int start = low == 0 ? -1 : Math.Max(0, low - length + 1); start <= low && start + length <= 13; start++)
            {
                if (start < 0 && Held(12) == 0) continue;
                int need = 0;
                ulong rest = counts;
                for (int p = start; p < start + length; p++)
                {
                    int v = p < 0 ? 12 : p, take = Math.Min(Held(v), each);
                    need += each - take;
                    rest -= (ulong)take << (v * 4);
                }
                if (need <= wilds) best = Math.Min(best, 1 + Plan(rest, wilds - need, spare, memo));
            }
        }
        return memo[key] = best;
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

    /// <summary>How many plays Difficult thinks through (<see cref="GdExpert"/>).</summary>
    const int Shortlist = 12;

    static GdCombo Lead(GdGame g, int seat, List<int> hand, GdLevel level, Random rng)
    {
        int lv = g.Level;
        var memo = new Dictionary<ulong, double>();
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
        var unseenPlays = level == GdLevel.Difficult && Cost(hand, lv, memo) <= 4
            ? GdCombos.Plays(Unseen(g, seat), lv).Where(c => !c.IsBomb).ToList()
            : null;

        var scored = new List<(double Score, GdCombo Play)>();
        // Difficult: a partner with one or two cards left gets a low single or pair to finish on.
        if (level == GdLevel.Difficult && partnerCards is 1 or 2 && oppLow > 2)
        {
            var feed = plays.Where(p => !p.IsBomb && Wilds(p, lv) == 0 && p.Cards.Count == partnerCards)
                .OrderBy(p => p.Rank).FirstOrDefault();
            if (feed is not null) scored.Add((double.MinValue, feed));
        }

        foreach (var p in plays)
        {
            var after = Without(hand, p.Cards);
            double score = Cost(after, lv, memo) + 0.04 * p.Rank - 0.05 * p.Cards.Count;
            score += 0.35 * Wilds(p, lv);
            if (p.IsBomb) score += 2.5;
            if (p.Rank >= GdCards.LevelOrder && !p.IsBomb) score += 0.6;   // keep jokers and level cards for control
            // An opponent nearly out: don't lead what they can match with their last cards.
            if (oppLow <= 3 && p.Cards.Count <= oppLow && p.Kind is GdKind.Single or GdKind.Pair or GdKind.Triple)
                score += 1.5 - 0.05 * p.Rank;
            // Difficult: a play nobody can beat without a bomb keeps the lead.
            if (unseenPlays is not null && !p.IsBomb && !unseenPlays.Any(u => GdCombos.Beats(u, p))) score -= 0.8;
            scored.Add((score, p));
        }
        if (level == GdLevel.Medium) return scored.MinBy(x => x.Score).Play;
        // Difficult: play the best few out in its head.
        return GdExpert.Choose(g, seat, scored.OrderBy(x => x.Score).Select(x => x.Play).Distinct().Take(Shortlist).ToList(), rng)!;
    }

    static GdCombo? Follow(GdGame g, int seat, List<int> hand, GdCombo last, GdLevel level, Random rng)
    {
        int lv = g.Level;
        var answers = GdCombos.Beating(hand, lv, last);
        if (answers.Count == 0) return null;
        var finishing = answers.FirstOrDefault(o => o.Cards.Count == hand.Count);
        if (finishing is not null) return finishing;

        bool partnerWinning = IsPartner(g.LastSeat, seat);
        if (level == GdLevel.Beginner)
        {
            if (rng.NextDouble() < 0.15) return null;
            if (partnerWinning && rng.NextDouble() < 0.6) return null;
            return answers[0];
        }

        int oppLow = OpponentLow(g, seat);
        int lastCards = g.Hands[g.LastSeat].Count;
        if (partnerWinning)
        {
            // Leave the partner's trick alone, unless it is weak and an opponent is about to go out.
            if (level == GdLevel.Medium && (oppLow > 3 || last.Rank >= 13 || last.IsBomb)) return null;
        }

        // Difficult: an opponent who just played and is almost out must be stopped.
        bool urgent = !partnerWinning && (lastCards <= (level == GdLevel.Difficult ? 5 : 3) || oppLow <= 2);

        var memo = new Dictionary<ulong, double>();
        double baseCost = Cost(hand, lv, memo);
        var scored = new List<(double Score, GdCombo Play)>();
        foreach (var o in answers)
        {
            double after = Cost(Without(hand, o.Cards), lv, memo);
            double change = after - baseCost + 1;   // 0 or less: this play was part of the plan anyway
            double score = change + 0.02 * o.Rank + 0.3 * Wilds(o, lv);
            if (o.IsBomb) score += urgent ? 0.3 : 1.6;
            if (!o.IsBomb && o.Rank >= GdCards.LevelOrder && last.Rank < 11 && hand.Count > 10 && !urgent) score += 0.8;
            scored.Add((score, o));
        }
        var (bestScore, best) = scored.MinBy(x => x.Score);

        // Pass when the cheapest answer costs too much, unless it is urgent.
        double limit = urgent ? 2.5 : best.IsBomb ? (oppLow <= 6 || baseCost <= 3 ? 1.2 : 0.4) : 0.8;
        if (partnerWinning) limit = Math.Min(limit, 0.3);
        var advice = bestScore <= limit && !(partnerWinning && (oppLow > 3 || last.Rank >= 13 || last.IsBomb)) ? best : null;
        if (level == GdLevel.Medium) return advice;
        // Difficult: play the best few, and passing, out in its head.
        var options = new List<GdCombo?> { advice };
        if (advice is not null) options.Add(null);
        options.AddRange(scored.OrderBy(x => x.Score).Select(x => x.Play).Where(p => p != advice).Take(Shortlist - options.Count));
        return GdExpert.Choose(g, seat, options, rng);
    }

    /// <summary>Cards this seat hasn't seen: not in its hand and not yet played.</summary>
    static List<int> Unseen(GdGame g, int seat)
    {
        var seen = new HashSet<int>(g.Hands[seat]);
        seen.UnionWith(g.Played);
        return Enumerable.Range(0, GdCards.Count).Where(c => !seen.Contains(c)).ToList();
    }
}
