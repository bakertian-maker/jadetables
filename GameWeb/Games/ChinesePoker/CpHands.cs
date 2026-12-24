using System.Numerics;
using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Games.ChinesePoker;

/// <summary>Poker hands, lowest first. The three-card front row can only be the first, second or fourth of these.</summary>
public enum CpKind { HighCard, Pair, TwoPairs, Triple, Straight, Flush, FullHouse, FourOfAKind, StraightFlush }

/// <summary>Special hands made of all 13 cards.</summary>
public enum CpSpecial : byte { None, SixPairs, ThreeStraights, ThreeFlushes, Dragon, PureDragon }

/// <summary>13 cards split into three rows: 3 in front, 5 in the middle, 5 at the back.</summary>
public sealed record CpLayout(IReadOnlyList<int> Front, IReadOnlyList<int> Middle, IReadOnlyList<int> Back)
{
    public IReadOnlyList<int> Row(int row) => row switch { 0 => Front, 1 => Middle, _ => Back };
    public IEnumerable<int> All => Front.Concat(Middle).Concat(Back);
    /// <summary>Right sizes, and no row stronger than the one behind it.</summary>
    public bool IsValid => Front.Count == 3 && Middle.Count == 5 && Back.Count == 5
        && CpHands.Value(Front) <= CpHands.Value(Middle) && CpHands.Value(Middle) <= CpHands.Value(Back);
}

/// <summary>
/// Cards and hand values. Cards are numbered as in <see cref="DdzCards"/> (rank × 4 + suit), so the
/// card pictures are shared; here the ace is high and the 2 is low. Suits never break ties.
/// </summary>
public static class CpHands
{
    public const int Rows = 3;

    /// <summary>2 … 14 (ace).</summary>
    public static int Rank(int card) => card / 4 == DdzCards.RankTwo ? 2 : card / 4 + 3;

    public static int Suit(int card) => card % 4;

    public static int RowSize(int row) => row == 0 ? 3 : 5;

    public static List<int> SortByRank(IEnumerable<int> cards) => cards.OrderByDescending(Rank).ThenBy(Suit).ToList();

    public static List<int> SortBySuit(IEnumerable<int> cards) => cards.OrderBy(Suit).ThenByDescending(Rank).ToList();

    /// <summary>A row's cards in reading order: the biggest group first (the three of a full house, then the pair).</summary>
    public static List<int> SortForRow(IReadOnlyList<int> cards)
    {
        var sorted = cards.OrderByDescending(c => cards.Count(d => Rank(d) == Rank(c))).ThenByDescending(Rank).ThenBy(Suit).ToList();
        // A-2-3-4-5: the ace is low, so it goes last.
        if (sorted.Count == 5 && Kind(Value(cards)) is CpKind.Straight or CpKind.StraightFlush && Rank(sorted[0]) == 14 && Rank(sorted[1]) == 5)
        {
            sorted.Add(sorted[0]);
            sorted.RemoveAt(0);
        }
        return sorted;
    }

    public static CpKind Kind(int value) => (CpKind)(value >> 20);

    /// <summary>
    /// The strength of three or five cards as one number: the kind, then the ranks that decide between
    /// equal kinds. Three cards never make a straight or flush. Works across row sizes, so a front pair of
    /// kings can be compared with a middle one.
    /// </summary>
    public static int Value(IReadOnlyList<int> cards)
    {
        Span<int> counts = stackalloc int[15];
        int ranks = 0;
        bool flush = cards.Count == 5;
        foreach (var c in cards)
        {
            counts[Rank(c)]++;
            ranks |= 1 << Rank(c);
            if (Suit(c) != Suit(cards[0])) flush = false;
        }

        if (cards.Count == 5 && BitOperations.PopCount((uint)ranks) == 5)
        {
            int straight = StraightTop(ranks);
            if (straight > 0) return Pack(flush ? CpKind.StraightFlush : CpKind.Straight, straight << 16);
        }

        // Ranks by how many there are, then by height.
        int key = 0, shift = 16, most = 0, second = 0;
        for (int n = 4; n >= 1; n--)
            for (int r = 14; r >= 2; r--)
                if (counts[r] == n)
                {
                    if (most == 0) most = n;
                    else if (second == 0) second = n;
                    key |= r << shift;
                    shift -= 4;
                }
        var kind = flush ? CpKind.Flush
            : most == 4 ? CpKind.FourOfAKind
            : most == 3 ? (second == 2 ? CpKind.FullHouse : CpKind.Triple)
            : most == 2 ? (second == 2 ? CpKind.TwoPairs : CpKind.Pair)
            : CpKind.HighCard;
        return Pack(kind, key);
    }

    static int Pack(CpKind kind, int key) => ((int)kind << 20) | key;

    /// <summary>The top card of five ranks in a row, 5 for A-2-3-4-5 (the lowest straight), or 0.</summary>
    static int StraightTop(int ranks)
    {
        if (ranks == ((1 << 14) | (1 << 2) | (1 << 3) | (1 << 4) | (1 << 5))) return 5;
        int low = BitOperations.TrailingZeroCount(ranks);
        return ranks >> low == 0b11111 ? low + 4 : 0;
    }

    /// <summary>Points for winning a row: 1, or more for a strong hand where it is hard to make.</summary>
    public static int RowPoints(int row, int value) => (row, Kind(value)) switch
    {
        (0, CpKind.Triple) => 3,
        (1, CpKind.FullHouse) => 2,
        (1, CpKind.FourOfAKind) => 8,
        (1, CpKind.StraightFlush) => 10,
        (2, CpKind.FourOfAKind) => 4,
        (2, CpKind.StraightFlush) => 5,
        _ => 1,
    };

    /// <summary>What a special hand collects from each opponent.</summary>
    public static int SpecialPoints(CpSpecial special) => special switch
    {
        CpSpecial.None => 0,
        CpSpecial.Dragon => 13,
        CpSpecial.PureDragon => 26,
        _ => 3,
    };

    /// <summary>The best special hand in these 13 cards, with the cards set out in rows to show it.</summary>
    public static CpSpecial FindSpecial(IReadOnlyList<int> hand, out CpLayout? shown)
    {
        shown = null;
        if (hand.Count != 13) return CpSpecial.None;
        var counts = new int[15];
        foreach (var c in hand) counts[Rank(c)]++;

        if (counts.All(n => n <= 1))
        {
            shown = InOrder(SortByRank(hand));
            return hand.All(c => Suit(c) == Suit(hand[0])) ? CpSpecial.PureDragon : CpSpecial.Dragon;
        }
        if (Flushes(hand) is { } flushes)
        {
            shown = flushes;
            return CpSpecial.ThreeFlushes;
        }
        if (Straights(hand, counts) is { } straights)
        {
            shown = straights;
            return CpSpecial.ThreeStraights;
        }
        // Four of a kind counts as two pairs, and the odd card may match a pair.
        if (counts.Sum(n => n / 2) == 6)
        {
            var odd = hand.First(c => counts[Rank(c)] % 2 == 1);
            shown = InOrder([.. SortByRank(hand.Where(c => c != odd)), odd]);
            return CpSpecial.SixPairs;
        }
        return CpSpecial.None;
    }

    static CpLayout InOrder(List<int> cards) => new(cards[..3], cards[3..8], cards[8..]);

    static CpLayout? Flushes(IReadOnlyList<int> hand)
    {
        var rows = new List<List<int>>();
        List<int>? front = null;
        foreach (var suit in hand.GroupBy(Suit))
        {
            var cards = SortByRank(suit);
            if (cards.Count % 5 == 3 && front is null)
            {
                front = cards[^3..];
                cards = cards[..^3];
            }
            if (cards.Count % 5 != 0) return null;
            for (int i = 0; i < cards.Count; i += 5) rows.Add(cards.GetRange(i, 5));
        }
        if (front is null || rows.Count != 2) return null;
        rows.Sort((a, b) => Value(a).CompareTo(Value(b)));
        return new CpLayout(front, rows[0], rows[1]);
    }

    static CpLayout? Straights(IReadOnlyList<int> hand, int[] counts)
    {
        // An ace may be low, so each run is named by its lowest rank, 1 being the low ace.
        for (int front = 1; front <= 12; front++)
            for (int middle = 1; middle <= 10; middle++)
                for (int back = middle; back <= 10; back++)
                {
                    var need = new int[15];
                    Add(need, front, 3);
                    Add(need, middle, 5);
                    Add(need, back, 5);
                    if (!need.AsSpan().SequenceEqual(counts)) continue;
                    var left = SortByRank(hand);
                    return new CpLayout(Take(left, front, 3), Take(left, middle, 5), Take(left, back, 5));
                }
        return null;

        static int At(int low, int i) => low + i == 1 ? 14 : low + i;
        static void Add(int[] need, int low, int length)
        {
            for (int i = 0; i < length; i++) need[At(low, i)]++;
        }
        static List<int> Take(List<int> left, int low, int length)
        {
            var row = new List<int>();
            for (int i = length - 1; i >= 0; i--)
            {
                int card = left.First(c => Rank(c) == At(low, i));
                left.Remove(card);
                row.Add(card);
            }
            return row;
        }
    }
}
