namespace GameWeb.Games.TienLen;

/// <summary>The plays in Tiến lên.</summary>
public enum TlKind { Single, Pair, Triple, Quad, Straight, PairRun }

/// <summary>
/// A play. <paramref name="Key"/> orders plays of the same kind and length: the power of the top card
/// (for four of a kind, its rank). <paramref name="Length"/> is the number of ranks in a straight or a
/// run of pairs.
/// </summary>
public sealed record TlCombo(TlKind Kind, int Key, IReadOnlyList<int> Cards, int Length)
{
    /// <summary>Four of a kind, or three or more pairs in a row: these "chop" 2s.</summary>
    public bool IsBomb => Kind == TlKind.Quad || (Kind == TlKind.PairRun && Length >= 3);

    /// <summary>How strong a bomb is: 3 pairs in a row 1, four of a kind 2, 4 pairs in a row 3, 5 pairs 4, 6 pairs 5.</summary>
    public int BombClass => Kind == TlKind.Quad ? 2 : Kind == TlKind.PairRun && Length >= 3 ? (Length == 3 ? 1 : Length) : 0;

    /// <summary>How many 2s this play is made of, if it is only 2s (a single, pair or three of 2s).</summary>
    public int TwosOnly => Kind is TlKind.Single or TlKind.Pair or TlKind.Triple && TlCards.IsTwo(Cards[0]) ? Cards.Count : 0;

    /// <summary>
    /// Does this play beat <paramref name="other"/>? A higher play of the same kind and size, or a bomb:
    /// any bomb beats a single 2; four of a kind or 4+ pairs in a row beat a pair of 2s; 5 pairs in a
    /// row beat three 2s; and a stronger bomb beats a weaker one.
    /// </summary>
    public bool Beats(TlCombo other)
    {
        if (Kind == other.Kind && Cards.Count == other.Cards.Count && Key > other.Key) return true;
        if (!IsBomb) return false;
        if (other.IsBomb) return BombClass > other.BombClass;
        return other.TwosOnly switch
        {
            1 => true,
            2 => BombClass >= 2,
            3 => BombClass >= 4,
            _ => false,
        };
    }

    /// <summary>A bomb that beat 2s or another bomb (not a same-kind play): the loser pays for it.</summary>
    public bool Chops(TlCombo other) => IsBomb && Beats(other) && (other.IsBomb || other.TwosOnly > 0);
}

public static class TlCombos
{
    /// <summary>
    /// Reads cards as a play: single, pair, three or four of a kind, a straight of 3 or more ranks in a
    /// row, or 3 or more pairs in a row. A 2 can't be part of a straight or a run of pairs.
    /// </summary>
    public static TlCombo? Read(IReadOnlyList<int> cards)
    {
        if (cards.Count == 0 || cards.Distinct().Count() != cards.Count || cards.Any(c => c is < 0 or >= TlCards.Count))
            return null;
        var list = cards.OrderBy(TlCards.Power).ToList();
        int top = TlCards.Power(list[^1]);
        var ranks = list.Select(TlCards.Rank).ToList();
        bool sameRank = ranks.All(r => r == ranks[0]);
        if (sameRank)
        {
            return list.Count switch
            {
                1 => new TlCombo(TlKind.Single, top, list, 1),
                2 => new TlCombo(TlKind.Pair, top, list, 1),
                3 => new TlCombo(TlKind.Triple, top, list, 1),
                4 => new TlCombo(TlKind.Quad, ranks[0], list, 1),
                _ => null,
            };
        }
        if (ranks[^1] == TlCards.RankTwo) return null;
        var distinct = ranks.Distinct().ToList();
        bool consecutive = distinct[^1] - distinct[0] == distinct.Count - 1;
        if (!consecutive) return null;
        if (list.Count >= 3 && distinct.Count == list.Count) return new TlCombo(TlKind.Straight, top, list, list.Count);
        if (list.Count >= 6 && list.Count % 2 == 0 && distinct.Count == list.Count / 2 && ranks.GroupBy(r => r).All(g => g.Count() == 2))
            return new TlCombo(TlKind.PairRun, top, list, list.Count / 2);
        return null;
    }

    /// <summary>
    /// The plays that can be made from <paramref name="hand"/>. For straights and runs of pairs, the
    /// lowest cards are used below the top rank and every choice of top card is listed (the top card
    /// is what decides which straight is higher), which keeps the list short.
    /// </summary>
    public static List<TlCombo> Plays(IReadOnlyList<int> hand)
    {
        var result = new List<TlCombo>();
        var byRank = ByRank(hand);
        foreach (var c in hand) result.Add(Read([c])!);
        foreach (var (rank, cards) in byRank)
        {
            foreach (var pair in Choose(cards, 2)) result.Add(Read(pair)!);
            foreach (var triple in Choose(cards, 3)) result.Add(Read(triple)!);
            if (cards.Count == 4) result.Add(Read(cards)!);
        }
        // Straights.
        for (int low = 0; low <= TlCards.RankAce - 2; low++)
        {
            for (int high = low + 2; high <= TlCards.RankAce && byRank.ContainsKey(high); high++)
            {
                if (!Enumerable.Range(low, high - low + 1).All(byRank.ContainsKey)) break;
                var below = Enumerable.Range(low, high - low).Select(r => byRank[r][0]).ToList();
                foreach (var top in byRank[high]) result.Add(Read([.. below, top])!);
            }
        }
        // Runs of pairs.
        for (int low = 0; low <= TlCards.RankAce - 2; low++)
        {
            for (int high = low + 2; high <= TlCards.RankAce; high++)
            {
                if (!Enumerable.Range(low, high - low + 1).All(r => byRank.TryGetValue(r, out var l) && l.Count >= 2)) break;
                var below = Enumerable.Range(low, high - low).SelectMany(r => byRank[r].Take(2)).ToList();
                foreach (var top in Choose(byRank[high], 2)) result.Add(Read([.. below, .. top])!);
            }
        }
        return result;
    }

    /// <summary>The plays in <paramref name="hand"/> that beat <paramref name="last"/>.</summary>
    public static List<TlCombo> Beating(IReadOnlyList<int> hand, TlCombo last) =>
        Plays(hand).Where(p => p.Beats(last)).ToList();

    public static Dictionary<int, List<int>> ByRank(IEnumerable<int> cards) =>
        cards.GroupBy(TlCards.Rank).ToDictionary(g => g.Key, g => g.OrderBy(TlCards.Power).ToList());

    internal static IEnumerable<List<int>> Choose(List<int> items, int k)
    {
        if (k == 0) { yield return []; yield break; }
        for (int i = 0; i <= items.Count - k; i++)
            foreach (var rest in Choose(items.GetRange(i + 1, items.Count - i - 1), k - 1))
                yield return [items[i], .. rest];
    }
}
