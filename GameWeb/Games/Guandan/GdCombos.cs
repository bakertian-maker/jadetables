namespace GameWeb.Games.Guandan;

public enum GdKind
{
    Single, Pair, Triple, FullHouse, Straight, Tube, Plate,
    Bomb, StraightFlush, JokerBomb,
}

/// <summary>
/// A legal play. <see cref="Rank"/> compares plays of the same kind: the value's order for singles,
/// pairs, triples, full houses (the triple) and bombs; the top card's natural value for straights,
/// tubes, plates and straight flushes (an ace played low counts as 1, so A-2-3-4-5 tops at 5).
/// </summary>
public sealed record GdCombo(GdKind Kind, int Rank, IReadOnlyList<int> Cards)
{
    public bool IsBomb => Kind is GdKind.Bomb or GdKind.StraightFlush or GdKind.JokerBomb;

    /// <summary>
    /// Bombs beat each other by size: four of a kind, five of a kind, a straight flush, six, seven,
    /// eight (and up, with wild cards), then the four jokers above everything.
    /// </summary>
    public int BombTier => Kind switch
    {
        GdKind.JokerBomb => 100,
        GdKind.StraightFlush => 5 * 2 + 1,
        GdKind.Bomb => Cards.Count * 2 + (Cards.Count >= 6 ? 2 : 0),
        _ => -1,
    };
}

/// <summary>Reading a set of cards as a Guandan play, and finding the plays in a hand.</summary>
public static class GdCombos
{
    /// <summary>True if <paramref name="play"/> may be played on <paramref name="last"/>.</summary>
    public static bool Beats(GdCombo play, GdCombo last)
    {
        if (play.IsBomb)
        {
            if (!last.IsBomb) return true;
            if (play.BombTier != last.BombTier) return play.BombTier > last.BombTier;
            return play.Rank > last.Rank;
        }
        if (last.IsBomb) return false;
        return play.Kind == last.Kind && play.Cards.Count == last.Cards.Count && play.Rank > last.Rank;
    }

    /// <summary>
    /// The play these cards make, or null if none. Cards that could be read several ways (wild cards make this common)
    /// are read the strongest way: five in a row of one suit is always a straight flush, and 9-9-J-J with a wild card
    /// is three jacks. When following, only what beats <paramref name="last"/> counts.
    /// </summary>
    public static GdCombo? Read(IReadOnlyList<int> cards, int level, GdCombo? last = null)
    {
        return Interpret(cards, level).Where(c => last is null || Beats(c, last))
            .OrderByDescending(c => c.BombTier).ThenByDescending(c => c.Rank).FirstOrDefault();
    }

    /// <summary>Every way these cards can be read as a play.</summary>
    public static List<GdCombo> Interpret(IReadOnlyList<int> cards, int level)
    {
        var result = new List<GdCombo>();
        int n = cards.Count;
        if (n == 0) return result;
        int wilds = cards.Count(c => GdCards.IsWild(c, level));
        var naturals = cards.Where(c => !GdCards.IsWild(c, level)).ToList();
        int small = naturals.Count(c => GdCards.Value(c) == GdCards.SmallJoker);
        int big = naturals.Count(c => GdCards.Value(c) == GdCards.BigJoker);
        int jokers = small + big;
        var counts = new int[15];
        foreach (var c in naturals) if (!GdCards.IsJoker(c)) counts[GdCards.Value(c)]++;

        void Add(GdKind kind, int rank) => result.Add(new GdCombo(kind, rank, cards.ToList()));

        if (n == 4 && small == 2 && big == 2) Add(GdKind.JokerBomb, 0);

        // Some wild cards may be played as themselves (a heart of the level), the rest as any card.
        for (int asSelf = 0; asSelf <= wilds; asSelf++)
        {
            int free = wilds - asSelf;
            var have = (int[])counts.Clone();
            have[level] += asSelf;
            int naturalCount = naturals.Count - jokers + asSelf;
            // Quick checks that rule most shapes out: how many values there are, and the most cards of one.
            int values = 0, most = 0;
            foreach (int k in have)
            {
                if (k > 0) values++;
                most = Math.Max(most, k);
            }

            // n-of-a-kind (single, pair, triple, bomb) of one value, or of jokers.
            if (jokers == 0)
            {
                for (int v = 2; v <= 14; v++)
                {
                    if (have[v] != naturalCount || have[v] + free != n) continue;
                    if (naturalCount == 0 && v != level) continue;   // all wild: they are the level's cards
                    var kind = n switch { 1 => GdKind.Single, 2 => GdKind.Pair, 3 => GdKind.Triple, _ => GdKind.Bomb };
                    Add(kind, GdCards.Order(v, level));
                }
                if (naturalCount == 0 && free == 0) { }   // nothing (n == 0 handled above)
            }
            else if (free == 0 && naturalCount == 0)
            {
                if (n == 1) Add(GdKind.Single, small == 1 ? GdCards.SmallJoker : GdCards.BigJoker);
                if (n == 2 && (small == 2 || big == 2)) Add(GdKind.Pair, small == 2 ? GdCards.SmallJoker : GdCards.BigJoker);
            }

            // Full house: a triple and a pair (the pair may be two of the same joker).
            if (n == 5 && values <= 2 && most <= 3)
            {
                for (int t = 2; t <= 14; t++)
                {
                    if (jokers > 0)
                    {
                        if (jokers == 2 && (small == 2 || big == 2) && Fits(have, free, (t, 3)) && naturalCount + free == 3)
                            Add(GdKind.FullHouse, GdCards.Order(t, level));
                        continue;
                    }
                    for (int p = 2; p <= 14; p++)
                        if (p != t && (values < 2 || have[t] > 0 && have[p] > 0) && Fits(have, free, (t, 3), (p, 2)))
                            Add(GdKind.FullHouse, GdCards.Order(t, level));
                }
            }

            if (jokers > 0) continue;

            // Runs: straights (5 singles), tubes (3 pairs), plates (2 triples). Natural values; ace high or low.
            void Runs(int length, int each, GdKind kind)
            {
                if (n != length * each || values > length || most > each) return;
                for (int start = 1; start + length - 1 <= 14; start++)
                {
                    var need = Enumerable.Range(start, length).Select(p => (GdCards.RunValue(p), each)).ToArray();
                    if (Fits(have, free, need)) Add(kind, start + length - 1);
                }
            }
            Runs(5, 1, GdKind.Straight);
            Runs(3, 2, GdKind.Tube);
            Runs(2, 3, GdKind.Plate);
        }

        // Straight flush: five in a row of one suit. Wild cards may fill gaps (or be the heart itself).
        if (n == 5 && jokers == 0)
        {
            for (int suit = 0; suit < 4; suit++)
            {
                for (int start = 1; start <= 10; start++)
                {
                    var run = Enumerable.Range(start, 5).Select(GdCards.RunValue).ToList();
                    int missing = 0;
                    bool ok = true;
                    var used = new HashSet<int>();
                    foreach (var c in naturals)
                    {
                        int v = GdCards.Value(c);
                        if (GdCards.Suit(c) != suit || !run.Contains(v) || !used.Add(v)) { ok = false; break; }
                    }
                    if (!ok) continue;
                    missing = 5 - used.Count;
                    // Leftover wild cards that aren't needed for gaps must be the heart of the level itself, in the run.
                    if (missing != wilds) continue;
                    Add(GdKind.StraightFlush, start + 4);
                }
            }
        }

        return result.DistinctBy(c => (c.Kind, c.Rank)).ToList();
    }

    /// <summary>True if the cards counted in <paramref name="have"/> exactly fill <paramref name="need"/> with <paramref name="free"/> wild cards.</summary>
    static bool Fits(int[] have, int free, params (int Value, int Count)[] need)
    {
        int missing = 0, used = 0;
        foreach (var (v, k) in need)
        {
            if (have[v] > k) return false;
            missing += k - have[v];
            used += have[v];
        }
        return missing == free && used == have.Sum();
    }

    // ------------------------------------------------------------------ finding plays in a hand

    /// <summary>
    /// The plays a hand could make (a representative set of cards for each kind and rank), each read as
    /// <see cref="Read"/> would read it. Used for hints and by the computer players.
    /// </summary>
    public static List<GdCombo> Plays(IReadOnlyList<int> hand, int level)
    {
        var wild = hand.Where(c => GdCards.IsWild(c, level)).ToList();
        var byValue = new List<int>[15];
        for (int v = 0; v < 15; v++) byValue[v] = [];
        var small = new List<int>();
        var big = new List<int>();
        foreach (var c in hand)
        {
            if (GdCards.IsWild(c, level)) continue;
            int v = GdCards.Value(c);
            if (v == GdCards.SmallJoker) small.Add(c);
            else if (v == GdCards.BigJoker) big.Add(c);
            else byValue[v].Add(c);
        }
        var found = new Dictionary<string, GdCombo>();
        void Try(List<int> cards)
        {
            // Only what the cards would count as when played: a bomb, or else the highest of each kind.
            var ways = Interpret(cards, level);
            var strongest = ways.Any(c => c.IsBomb)
                ? [ways.OrderByDescending(c => c.BombTier).ThenByDescending(c => c.Rank).First()]
                : ways.GroupBy(c => c.Kind).Select(k => k.MaxBy(c => c.Rank)!);
            foreach (var combo in strongest)
            {
                var key = $"{combo.Kind}/{combo.Rank}/{cards.Count}";
                // Prefer the version that uses fewest wild cards.
                if (!found.TryGetValue(key, out var old) || old.Cards.Count(c => GdCards.IsWild(c, level)) > cards.Count(c => GdCards.IsWild(c, level)))
                    found[key] = combo;
            }
        }
        List<int> Take(int v, int k, ref int wildsUsed)
        {
            var list = byValue[v].Take(k).ToList();
            int short_ = k - list.Count;
            for (int i = 0; i < short_; i++) list.Add(wild[wildsUsed++]);
            return list;
        }

        // n of a kind, from singles up to bombs.
        for (int v = 2; v <= 14; v++)
        {
            int have = byValue[v].Count;
            for (int k = 1; k <= have + wild.Count; k++)
            {
                if (have == 0 && v != level) break;
                int w = 0;
                if (k - have > wild.Count) break;
                var cards = Take(v, Math.Min(k, have), ref w);
                while (cards.Count < k) cards.Add(wild[w++]);
                if (k - Math.Min(k, have) > 0 && have == 0) { }   // only level cards from wilds
                Try(cards);
            }
        }
        if (wild.Count > 0) Try([wild[0]]);
        if (wild.Count == 2) Try([.. wild]);
        if (small.Count > 0) Try([small[0]]);
        if (big.Count > 0) Try([big[0]]);
        if (small.Count == 2) Try([.. small]);
        if (big.Count == 2) Try([.. big]);
        if (small.Count == 2 && big.Count == 2) Try([.. small, .. big]);

        // Full houses: each triple with each pair.
        var triples = new List<(int V, List<int> Cards, int Wilds)>();
        var pairs = new List<(int V, List<int> Cards, int Wilds)>();
        for (int v = 2; v <= 14; v++)
        {
            int have = byValue[v].Count;
            for (int k = 2; k <= 3; k++)
            {
                int need = Math.Max(0, k - have);
                if (have == 0 || need > wild.Count) continue;
                var cards = byValue[v].Take(k).ToList();
                (k == 3 ? triples : pairs).Add((v, cards, need));
            }
        }
        if (small.Count == 2) pairs.Add((GdCards.SmallJoker, [.. small], 0));
        if (big.Count == 2) pairs.Add((GdCards.BigJoker, [.. big], 0));
        foreach (var t in triples)
            foreach (var p in pairs)
            {
                if (p.V == t.V || t.Wilds + p.Wilds > wild.Count) continue;
                var cards = t.Cards.Concat(p.Cards).ToList();
                cards.AddRange(wild.Take(t.Wilds + p.Wilds));
                Try(cards);
            }

        // Runs.
        void Runs(int length, int each)
        {
            for (int start = 1; start + length - 1 <= 14; start++)
            {
                var cards = new List<int>();
                int need = 0;
                foreach (var p in Enumerable.Range(start, length))
                {
                    var have = byValue[GdCards.RunValue(p)];
                    cards.AddRange(have.Take(each));
                    need += Math.Max(0, each - have.Count);
                }
                if (need > wild.Count || need == length * each) continue;
                // Five of one suit would be a straight flush: use another suit where there is one, for a plain straight.
                if (each == 1 && cards.All(c => GdCards.Suit(c) == GdCards.Suit(cards[0])))
                    for (int i = 0; i < cards.Count; i++)
                    {
                        int other = byValue[GdCards.Value(cards[i])].FindIndex(c => GdCards.Suit(c) != GdCards.Suit(cards[i]));
                        if (other < 0) continue;
                        cards[i] = byValue[GdCards.Value(cards[i])][other];
                        break;
                    }
                cards.AddRange(wild.Take(need));
                Try(cards);
            }
        }
        Runs(5, 1);
        Runs(3, 2);
        Runs(2, 3);

        // Straight flushes.
        for (int suit = 0; suit < 4; suit++)
            for (int start = 1; start <= 10; start++)
            {
                var cards = new List<int>();
                int need = 0;
                foreach (var p in Enumerable.Range(start, 5))
                {
                    int v = GdCards.RunValue(p);
                    var match = hand.FirstOrDefault(c => !GdCards.IsWild(c, level) && GdCards.Value(c) == v && GdCards.Suit(c) == suit, -1);
                    if (match >= 0) cards.Add(match); else need++;
                }
                if (need > wild.Count || need >= 4) continue;
                cards.AddRange(wild.Take(need));
                Try(cards);
            }

        return found.Values.OrderBy(c => c.IsBomb ? 1 : 0).ThenBy(c => c.BombTier).ThenBy(c => c.Rank).ToList();
    }

    /// <summary>The plays from this hand that may be played on <paramref name="last"/>, cheapest first.</summary>
    public static List<GdCombo> Beating(IReadOnlyList<int> hand, int level, GdCombo last) =>
        Plays(hand, level).Where(c => Beats(c, last)).ToList();
}
