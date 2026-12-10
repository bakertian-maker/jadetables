using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Games.Guandan;

/// <summary>
/// The 108-card Guandan pack: two Dou Dizhu decks. Card c is deck c / 54 and face c % 54, the face
/// numbered as in <see cref="DdzCards"/> (so the same card pictures are used). Values are natural:
/// 2 … 10, J 11, Q 12, K 13, A 14, small joker 16, big joker 17. In play, the current level's
/// cards rank just under the jokers (value 15), and the two hearts of that level are wild.
/// </summary>
public static class GdCards
{
    public const int Count = 108;
    public const int Hearts = 1;
    public const int LevelOrder = 15;
    public const int SmallJoker = 16;
    public const int BigJoker = 17;

    public static int Face(int card) => card % 54;

    /// <summary>Natural value: 2–14 (A = 14), 16 small joker, 17 big joker.</summary>
    public static int Value(int card)
    {
        int f = Face(card);
        if (f == DdzCards.SmallJoker) return SmallJoker;
        if (f == DdzCards.BigJoker) return BigJoker;
        int r = f / 4;   // Dou Dizhu rank: 0 = 3 … 11 = A, 12 = 2
        return r == 12 ? 2 : r + 3;
    }

    /// <summary>0 ♠, 1 ♥, 2 ♣, 3 ♦; −1 for jokers.</summary>
    public static int Suit(int card) => DdzCards.Suit(Face(card));

    public static bool IsJoker(int card) => Value(card) >= SmallJoker;

    /// <summary>A heart of the current level: it can stand for any card but a joker (逢人配).</summary>
    public static bool IsWild(int card, int level) => Suit(card) == Hearts && Value(card) == level;

    /// <summary>How a value ranks for singles, pairs, triples and bombs: the level's cards just below the jokers.</summary>
    public static int Order(int value, int level) => value == level ? LevelOrder : value;

    static readonly string[] Labels = ["", "", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A"];

    /// <summary>"2" … "A" for a level or value.</summary>
    public static string Label(int value) => value is >= 2 and <= 14 ? Labels[value] : "";

    /// <summary>The value at a straight position 1–14, where 1 is an ace played low (A-2-3-4-5).</summary>
    public static int RunValue(int position) => position == 1 ? 14 : position;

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

    /// <summary>Highest first, as players hold them: jokers, wild hearts, the level's cards, then A down to 2.</summary>
    public static List<int> SortForDisplay(IEnumerable<int> cards, int level) =>
        cards.OrderByDescending(c => Order(Value(c), level) * 2 + (IsWild(c, level) ? 1 : 0))
             .ThenBy(Suit).ThenBy(c => c).ToList();
}
