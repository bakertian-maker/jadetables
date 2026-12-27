using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Games.TienLen;

/// <summary>
/// The 52-card Tiến lên pack. A card is numbered as in <see cref="DdzCards"/> (rank × 4 + suit, 3 lowest
/// and 2 highest), so the card pictures are shared. Tiến lên ranks the suits ♠ lowest, then ♣, ♦, ♥.
/// <see cref="Power"/> orders every card: 3♠ = 0 up to 2♥ = 51.
/// </summary>
public static class TlCards
{
    public const int Count = 52;
    public const int ThreeOfSpades = 0;   // rank 0, suit 0 (♠)
    public const int RankAce = DdzCards.RankAce;
    public const int RankTwo = DdzCards.RankTwo;

    /// <summary>0 = 3 … 11 = A, 12 = 2.</summary>
    public static int Rank(int card) => card / 4;

    /// <summary>The card's suit as Dou Dizhu numbers it: 0 ♠, 1 ♥, 2 ♣, 3 ♦.</summary>
    public static int Suit(int card) => card % 4;

    /// <summary>Suit strength: 0 ♠, 1 ♣, 2 ♦, 3 ♥.</summary>
    public static int SuitRank(int card) => (card % 4) switch { 0 => 0, 2 => 1, 3 => 2, _ => 3 };

    /// <summary>Every card in order, 3♠ = 0 … 2♥ = 51.</summary>
    public static int Power(int card) => Rank(card) * 4 + SuitRank(card);

    public static bool IsTwo(int card) => Rank(card) == RankTwo;
    /// <summary>♦ and ♥ 2s are worth double when chopped or left in hand.</summary>
    public static bool IsRed(int card) => Suit(card) is 1 or 3;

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

    /// <summary>Highest first, as players hold them.</summary>
    public static List<int> SortForDisplay(IEnumerable<int> cards) => cards.OrderByDescending(Power).ToList();

    /// <summary>"10♠", "2♥" …</summary>
    public static string Label(int card) => DdzCards.RankLabel(card) + DdzCards.SuitSymbol(card);

    /// <summary>Test notation: "3S 10H 2D" (S ♠, H ♥, C ♣, D ♦).</summary>
    public static List<int> Parse(string text)
    {
        string[] labels = ["3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A", "2"];
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Array.IndexOf(labels, s[..^1]) * 4 + "SHCD".IndexOf(s[^1]))
            .ToList();
    }
}
