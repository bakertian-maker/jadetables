using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Games.BigTwo;

/// <summary>
/// The 52-card Big Two pack. A card is numbered as in <see cref="DdzCards"/> (rank × 4 + suit, 3 lowest
/// and 2 highest), so the Dou Dizhu card pictures are reused. Big Two also ranks the suits:
/// ♦ lowest, then ♣, ♥, ♠. <see cref="Power"/> orders every card: 3♦ = 0 up to 2♠ = 51.
/// </summary>
public static class BtCards
{
    public const int Count = 52;
    public const int ThreeOfDiamonds = 3;   // rank 0, suit 3 (♦)
    public const int RankAce = DdzCards.RankAce;
    public const int RankTwo = DdzCards.RankTwo;

    /// <summary>0 = 3 … 11 = A, 12 = 2.</summary>
    public static int Rank(int card) => card / 4;

    /// <summary>The card's suit as Dou Dizhu numbers it: 0 ♠, 1 ♥, 2 ♣, 3 ♦.</summary>
    public static int Suit(int card) => card % 4;

    /// <summary>Suit strength: 0 ♦, 1 ♣, 2 ♥, 3 ♠.</summary>
    public static int SuitRank(int card) => 3 - card % 4;

    /// <summary>Every card in order, 3♦ = 0 … 2♠ = 51.</summary>
    public static int Power(int card) => Rank(card) * 4 + SuitRank(card);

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

    /// <summary>"3" … "A", "2".</summary>
    public static string RankLabel(int rank) => DdzCards.RankLabelOf(rank);

    /// <summary>"10♠", "2♦" …</summary>
    public static string Label(int card) => DdzCards.RankLabel(card) + DdzCards.SuitSymbol(card);
}
