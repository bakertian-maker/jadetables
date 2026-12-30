namespace GameWeb.Games.RunFast;

/// <summary>
/// The plays in Run Fast. Three of a kind must carry two cards (三带二) and a plane two cards per
/// three, except as a player's very last cards, when fewer may be carried.
/// </summary>
public enum RfKind { Single, Pair, PairRun, Straight, TripleWithTwo, Plane, Bomb }

/// <summary>A play. <paramref name="Key"/> is the rank that decides it (the top rank for runs); <paramref name="Length"/> the ranks in a run.</summary>
public sealed record RfCombo(RfKind Kind, int Key, IReadOnlyList<int> Cards, int Length)
{
    public bool IsBomb => Kind == RfKind.Bomb;

    /// <summary>A bomb beats anything but a higher bomb; otherwise the same kind and length, higher key.</summary>
    public bool Beats(RfCombo other)
    {
        if (IsBomb) return !other.IsBomb || Key > other.Key;
        if (other.IsBomb) return false;
        return Kind == other.Kind && Length == other.Length && Key > other.Key;
    }
}

public static class RfCombos
{
    static int[] Counts(IEnumerable<int> cards)
    {
        var c = new int[13];
        foreach (var x in cards) c[RfCards.Rank(x)]++;
        return c;
    }

    /// <summary>
    /// Reads cards as a play. With <paramref name="lastCards"/> (they are all the player has left), three of
    /// a kind may carry fewer than two cards, and a plane fewer than two per three. Threes in a row can sometimes be
    /// read as more than one plane: the longest and then the highest counts, of those that beat <paramref name="last"/>.
    /// </summary>
    public static RfCombo? Read(IReadOnlyList<int> cards, bool lastCards = false, RfCombo? last = null) =>
        Interpret(cards, lastCards).FirstOrDefault(p => last is null || p.Beats(last));

    /// <summary>Every way these cards can be read as a play, the best first.</summary>
    static IEnumerable<RfCombo> Interpret(IReadOnlyList<int> cards, bool lastCards)
    {
        int n = cards.Count;
        if (n == 0 || cards.Distinct().Count() != n) yield break;
        var list = cards.OrderBy(c => c).ToList();
        var counts = Counts(list);
        var ranks = Enumerable.Range(0, 13).Where(r => counts[r] > 0).ToList();
        int top = ranks[^1];
        bool Consecutive(List<int> rs) => rs.Count > 0 && rs[^1] - rs[0] == rs.Count - 1 && rs[^1] < RfCards.RankTwo;

        RfCombo? simple = null;
        if (n == 1) simple = new RfCombo(RfKind.Single, top, list, 1);
        else if (n == 2 && ranks.Count == 1) simple = new RfCombo(RfKind.Pair, top, list, 1);
        else if (n == 4 && ranks.Count == 1) simple = new RfCombo(RfKind.Bomb, top, list, 1);
        else if (n >= 5 && ranks.Count == n && Consecutive(ranks)) simple = new RfCombo(RfKind.Straight, top, list, n);
        else if (n >= 4 && n % 2 == 0 && ranks.All(r => counts[r] == 2) && ranks.Count == n / 2 && Consecutive(ranks))
            simple = new RfCombo(RfKind.PairRun, top, list, n / 2);
        if (simple is not null)
        {
            yield return simple;
            yield break;
        }

        // Triples and planes: the runs of ranks with three or more cards.
        var triples = Enumerable.Range(0, 13).Where(r => counts[r] >= 3).ToList();
        for (int len = triples.Count; len >= 1; len--)
        {
            for (int i = triples.Count - len; i >= 0; i--)
            {
                var run = triples.GetRange(i, len);
                if (len >= 2 && !Consecutive(run)) continue;
                int kickers = n - 3 * len;
                if (kickers < 0) continue;
                bool full = kickers == 2 * len;
                if (!full && !(lastCards && kickers < 2 * len)) continue;
                // Kickers mustn't be cards of the triples' own ranks beyond the three.
                if (run.Any(r => counts[r] > 3)) continue;
                var kind = len == 1 ? RfKind.TripleWithTwo : RfKind.Plane;
                yield return new RfCombo(kind, run[^1], list, len);
            }
        }
    }

    static List<int> Take(Dictionary<int, List<int>> byRank, int rank, int k) => byRank[rank].Take(k).ToList();

    /// <summary>
    /// The plays that can be made from <paramref name="hand"/>, with kickers chosen from the hand's
    /// lowest spare cards (any two will do, so the list stays short).
    /// </summary>
    public static List<RfCombo> Plays(IReadOnlyList<int> hand)
    {
        var result = new List<RfCombo>();
        var byRank = hand.GroupBy(RfCards.Rank).ToDictionary(g => g.Key, g => g.OrderBy(c => c).ToList());
        bool all(int n) => hand.Count == n;
        foreach (var c in hand) result.Add(Read([c])!);
        foreach (var (rank, cards) in byRank)
        {
            if (cards.Count >= 2) result.Add(Read(cards.Take(2).ToList())!);
            if (cards.Count == 4) result.Add(Read(cards)!);
        }
        // Straights and runs of pairs.
        for (int low = 0; low < RfCards.RankTwo; low++)
        {
            for (int high = low; high < RfCards.RankTwo && byRank.ContainsKey(high); high++)
            {
                int len = high - low + 1;
                if (len >= 5) result.Add(Read(Enumerable.Range(low, len).Select(r => byRank[r][0]).ToList())!);
            }
            for (int high = low; high < RfCards.RankTwo && byRank.TryGetValue(high, out var l) && l.Count >= 2; high++)
            {
                int len = high - low + 1;
                if (len >= 2) result.Add(Read(Enumerable.Range(low, len).SelectMany(r => Take(byRank, r, 2)).ToList())!);
            }
        }
        // Three with two, and planes, with low kickers. The threes may come out of a bomb.
        var tripleRanks = byRank.Where(kv => kv.Value.Count >= 3).Select(kv => kv.Key).OrderBy(r => r).ToList();
        foreach (var r in tripleRanks)
        {
            var three = Take(byRank, r, 3);
            var spare = hand.Where(c => RfCards.Rank(c) != r).OrderBy(c => c).ToList();
            if (spare.Count >= 2)
            {
                foreach (var kick in RfCombosChoose(spare.Take(5).ToList(), 2))
                    if (Read([.. three, .. kick]) is { } p) result.Add(p);
            }
            else if (Read([.. three, .. spare], lastCards: all(3 + spare.Count)) is { } last) result.Add(last);
        }
        for (int i = 0; i < tripleRanks.Count; i++)
        {
            for (int j = i + 1; j < tripleRanks.Count && tripleRanks[j] == tripleRanks[j - 1] + 1 && tripleRanks[j] < RfCards.RankTwo; j++)
            {
                var run = tripleRanks.GetRange(i, j - i + 1);
                var body = run.SelectMany(r => Take(byRank, r, 3)).ToList();
                var spare = hand.Where(c => !run.Contains(RfCards.Rank(c))).OrderBy(c => c).ToList();
                int need = 2 * run.Count;
                var kick = spare.Take(need).ToList();
                if (Read([.. body, .. kick], lastCards: hand.Count == body.Count + kick.Count) is { } p) result.Add(p);
            }
        }
        return result;
    }

    /// <summary>The plays in <paramref name="hand"/> that beat <paramref name="last"/> (as last cards too, where allowed).</summary>
    public static List<RfCombo> Beating(IReadOnlyList<int> hand, RfCombo last)
    {
        var list = Plays(hand).Where(p => p.Beats(last)).ToList();
        // Going out with three and fewer than two cards counts as three-with-two.
        if (Read(hand, lastCards: true, last) is { } all && !list.Any(p => p.Cards.Count == hand.Count)) list.Add(all);
        return list;
    }

    internal static IEnumerable<List<int>> RfCombosChoose(List<int> items, int k)
    {
        if (k == 0) { yield return []; yield break; }
        for (int i = 0; i <= items.Count - k; i++)
            foreach (var rest in RfCombosChoose(items.GetRange(i + 1, items.Count - i - 1), k - 1))
                yield return [items[i], .. rest];
    }
}
