using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Games.Tractor;

/// <summary>
/// The 108-card Tractor pack: two Dou Dizhu decks. Card c is deck c / 54 and face c % 54, the face
/// numbered as in <see cref="DdzCards"/>, so the same card pictures are used and two cards with the
/// same face make a pair. Values: 2 … 10, J 11, Q 12, K 13, A 14, small joker 16, big joker 17.
/// </summary>
public static class TrCards
{
    public const int Count = 108;
    public const int SmallJoker = 16;
    public const int BigJoker = 17;
    public const int Groups = 5;          // ♠ ♥ ♣ ♦ and trumps
    public const int TrumpGroup = 4;

    public static int Face(int card) => card % 54;

    public static int Value(int card)
    {
        int f = Face(card);
        if (f == DdzCards.SmallJoker) return SmallJoker;
        if (f == DdzCards.BigJoker) return BigJoker;
        int r = f / 4;   // Dou Dizhu rank: 0 = 3 … 11 = A, 12 = 2
        return r == 12 ? 2 : r + 3;
    }

    /// <summary>0 ♠, 1 ♥, 2 ♣, 3 ♦; −1 for jokers.</summary>
    public static int Suit(int card) => Value(card) >= SmallJoker ? -1 : DdzCards.Suit(Face(card));

    public static bool IsJoker(int card) => Value(card) >= SmallJoker;

    /// <summary>Points in the card: 5s are worth 5, 10s and Ks 10. 200 in the whole pack.</summary>
    public static int Points(int card) => Value(card) switch { 5 => 5, 10 or 13 => 10, _ => 0 };

    public static int Points(IEnumerable<int> cards) => cards.Sum(Points);

    static readonly string[] Labels = ["", "", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A"];

    /// <summary>"2" … "A" for a level.</summary>
    public static string LevelLabel(int value) => value is >= 2 and <= 14 ? Labels[value] : "";

    /// <summary>"10♠", "A♥", "小王" style short text for logs.</summary>
    public static string Label(int card) => DdzCards.RankLabel(Face(card)) + (IsJoker(card) ? "" : DdzCards.SuitSymbol(Face(card)));

    public static List<int> ShuffledPack(Random rng)
    {
        var pack = Enumerable.Range(0, Count).ToList();
        for (int i = pack.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (pack[i], pack[j]) = (pack[j], pack[i]);
        }
        return pack;
    }

    /// <summary>Test notation: "AS 10H BJ SJ" (S ♠, H ♥, C ♣, D ♦; SJ small joker, BJ big joker). A second copy of a card gets the second deck.</summary>
    public static List<int> Parse(string text, HashSet<int>? used = null)
    {
        used ??= [];
        string[] labels = ["3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A", "2"];
        var list = new List<int>();
        foreach (var s in text.Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            int face = s switch
            {
                "SJ" => DdzCards.SmallJoker,
                "BJ" => DdzCards.BigJoker,
                _ => Array.IndexOf(labels, s[..^1]) * 4 + "SHCD".IndexOf(s[^1]),
            };
            int card = used.Contains(face) ? face + 54 : face;
            used.Add(card);
            list.Add(card);
        }
        return list;
    }
}

/// <summary>
/// What is trump this deal: every joker, every card of the level's rank, and (unless it's no-trump)
/// every card of the trump suit. The order of trumps, from the top: big joker, small joker, the level
/// card of the trump suit, the level cards of the other suits (equal to each other), then the trump
/// suit from A down.
/// </summary>
public sealed record TrTrump(int Level, int Suit)
{
    public bool NoTrump => Suit < 0;

    public bool IsTrump(int card) => TrCards.IsJoker(card) || TrCards.Value(card) == Level || (!NoTrump && TrCards.Suit(card) == Suit);

    /// <summary>The "suit" a card follows as: 0–3 for plain suits, 4 for every trump.</summary>
    public int Group(int card) => IsTrump(card) ? TrCards.TrumpGroup : TrCards.Suit(card);

    /// <summary>
    /// The card's rank within its group, counting up from 0 with no gaps (the level's rank is taken out
    /// of the plain suits, so 6-8 is consecutive at level 7). Off-suit level cards share an order.
    /// </summary>
    public int Order(int card)
    {
        int v = TrCards.Value(card);
        if (NoTrump && IsTrump(card)) return v == TrCards.BigJoker ? 2 : v == TrCards.SmallJoker ? 1 : 0;
        if (v == TrCards.BigJoker) return 15;
        if (v == TrCards.SmallJoker) return 14;
        if (v == Level) return TrCards.Suit(card) == Suit ? 13 : 12;
        return v - 2 - (v > Level ? 1 : 0);
    }

    /// <summary>Highest first within a group, groups as players like them: trumps, then ♠ ♥ ♣ ♦.</summary>
    public List<int> SortForDisplay(IEnumerable<int> cards) => cards
        .OrderByDescending(c => Group(c) == TrCards.TrumpGroup)
        .ThenBy(c => Group(c) == TrCards.TrumpGroup ? 0 : SuitRank(TrCards.Suit(c)))
        .ThenByDescending(Order)
        .ThenBy(c => TrCards.Suit(c))
        .ThenBy(c => c)
        .ToList();

    /// <summary>Display order of plain suits: ♠ ♥ ♣ ♦ with the trump suit (if any) already moved out.</summary>
    static int SuitRank(int suit) => suit switch { 0 => 0, 1 => 1, 2 => 2, _ => 3 };
}
