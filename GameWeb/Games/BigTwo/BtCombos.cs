namespace GameWeb.Games.BigTwo;

/// <summary>The plays in Big Two. The five-card hands rank in this order, lowest first.</summary>
public enum BtKind { Single, Pair, Triple, Straight, Flush, FullHouse, FourOfAKind, StraightFlush }

/// <summary>
/// A play. <paramref name="Key"/> orders plays of the same kind: the top card's power for singles,
/// pairs, straights, flushes and straight flushes; the rank of the three or four for triples, full
/// houses and four of a kind.
/// </summary>
public sealed record BtCombo(BtKind Kind, int Key, IReadOnlyList<int> Cards)
{
    public bool IsFive => Cards.Count == 5;

    /// <summary>Does this play beat <paramref name="other"/>? Same number of cards; five-card hands by kind, then key.</summary>
    public bool Beats(BtCombo other)
    {
        if (Cards.Count != other.Cards.Count) return false;
        if (IsFive && Kind != other.Kind) return Kind > other.Kind;
        return Kind == other.Kind && Key > other.Key;
    }
}

public static class BtCombos
{
    /// <summary>
    /// Reads cards as a play: a single, a pair, three of a kind, or a five-card hand. Straights are
    /// five ranks in a row from 3-4-5-6-7 up to 10-J-Q-K-A; a 2 cannot be part of one.
    /// </summary>
    public static BtCombo? Read(IReadOnlyList<int> cards)
    {
        if (cards.Count == 0 || cards.Distinct().Count() != cards.Count || cards.Any(c => c is < 0 or >= BtCards.Count))
            return null;
        var list = cards.OrderBy(BtCards.Power).ToList();
        int top = BtCards.Power(list[^1]);
        bool sameRank = list.All(c => BtCards.Rank(c) == BtCards.Rank(list[0]));
        switch (list.Count)
        {
            case 1: return new BtCombo(BtKind.Single, top, list);
            case 2: return sameRank ? new BtCombo(BtKind.Pair, top, list) : null;
            case 3: return sameRank ? new BtCombo(BtKind.Triple, BtCards.Rank(list[0]), list) : null;
            case 5: return ReadFive(list);
            default: return null;
        }
    }

    static BtCombo? ReadFive(List<int> list)
    {
        var ranks = list.Select(BtCards.Rank).ToList();
        bool flush = list.All(c => BtCards.Suit(c) == BtCards.Suit(list[0]));
        bool straight = ranks.Distinct().Count() == 5 && ranks[^1] - ranks[0] == 4 && ranks[^1] <= BtCards.RankAce;
        int top = BtCards.Power(list[^1]);
        if (straight && flush) return new BtCombo(BtKind.StraightFlush, top, list);
        var groups = ranks.GroupBy(r => r).OrderByDescending(g => g.Count()).ToList();
        if (groups[0].Count() == 4) return new BtCombo(BtKind.FourOfAKind, groups[0].Key, list);
        if (groups[0].Count() == 3 && groups[1].Count() == 2) return new BtCombo(BtKind.FullHouse, groups[0].Key, list);
        if (flush) return new BtCombo(BtKind.Flush, top, list);
        if (straight) return new BtCombo(BtKind.Straight, top, list);
        return null;
    }

    /// <summary>Every play that can be made from <paramref name="hand"/>.</summary>
    public static List<BtCombo> Plays(IReadOnlyList<int> hand)
    {
        var result = new List<BtCombo>();
        var byRank = hand.GroupBy(BtCards.Rank).ToDictionary(g => g.Key, g => g.OrderBy(BtCards.Power).ToList());
        foreach (var c in hand) result.Add(new BtCombo(BtKind.Single, BtCards.Power(c), [c]));
        foreach (var (rank, cards) in byRank)
        {
            foreach (var pair in Choose(cards, 2)) result.Add(Read(pair)!);
            foreach (var triple in Choose(cards, 3)) result.Add(Read(triple)!);
        }
        result.AddRange(FiveCardHands(hand, byRank));
        return result;
    }

    /// <summary>All five-card hands in <paramref name="hand"/>.</summary>
    public static List<BtCombo> FiveCardHands(IReadOnlyList<int> hand) =>
        FiveCardHands(hand, hand.GroupBy(BtCards.Rank).ToDictionary(g => g.Key, g => g.OrderBy(BtCards.Power).ToList()));

    static List<BtCombo> FiveCardHands(IReadOnlyList<int> hand, Dictionary<int, List<int>> byRank)
    {
        var result = new List<BtCombo>();
        if (hand.Count < 5) return result;

        // Straights (and straight flushes): every way of picking one card of each of five ranks in a row.
        for (int low = 0; low + 4 <= BtCards.RankAce; low++)
        {
            if (!Enumerable.Range(low, 5).All(byRank.ContainsKey)) continue;
            foreach (var pick in Product(Enumerable.Range(low, 5).Select(r => byRank[r]).ToList()))
                result.Add(Read(pick)!);
        }
        // Flushes that are not straights.
        foreach (var suit in hand.GroupBy(BtCards.Suit).Where(g => g.Count() >= 5))
            foreach (var five in Choose(suit.ToList(), 5))
                if (Read(five) is { Kind: BtKind.Flush } f) result.Add(f);
        // Full houses and four of a kind.
        foreach (var (rank, cards) in byRank)
        {
            if (cards.Count >= 3)
                foreach (var triple in Choose(cards, 3))
                    foreach (var (other, otherCards) in byRank)
                        if (other != rank && otherCards.Count >= 2)
                            foreach (var pair in Choose(otherCards, 2))
                                result.Add(Read([.. triple, .. pair])!);
            if (cards.Count == 4)
                foreach (var kicker in hand.Where(c => BtCards.Rank(c) != rank))
                    result.Add(Read([.. cards, kicker])!);
        }
        return result;
    }

    /// <summary>The plays in <paramref name="hand"/> that beat <paramref name="last"/>.</summary>
    public static List<BtCombo> Beating(IReadOnlyList<int> hand, BtCombo last) =>
        last.IsFive ? FiveCardHands(hand).Where(p => p.Beats(last)).ToList()
                    : Plays(hand).Where(p => p.Cards.Count == last.Cards.Count && p.Beats(last)).ToList();

    internal static IEnumerable<List<int>> Choose(List<int> items, int k)
    {
        if (k == 0) { yield return []; yield break; }
        for (int i = 0; i <= items.Count - k; i++)
            foreach (var rest in Choose(items.GetRange(i + 1, items.Count - i - 1), k - 1))
                yield return [items[i], .. rest];
    }

    static IEnumerable<List<int>> Product(List<List<int>> choices, int index = 0)
    {
        if (index == choices.Count) { yield return []; yield break; }
        foreach (var c in choices[index])
            foreach (var rest in Product(choices, index + 1))
                yield return [c, .. rest];
    }
}
