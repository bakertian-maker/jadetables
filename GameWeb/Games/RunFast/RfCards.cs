using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Games.RunFast;

/// <summary>
/// The 48-card Run Fast pack: a standard pack without the jokers, three of the 2s (only 2♠ stays) and
/// A♠. Cards are numbered as in <see cref="DdzCards"/> (rank × 4 + suit; rank 0 = 3 … 11 = A, 12 = 2),
/// so the Dou Dizhu card pictures are used. Suits don't rank: only 3♠ matters, for the first lead.
/// </summary>
public static class RfCards
{
    public const int ThreeOfSpades = 0;
    public const int RankAce = DdzCards.RankAce;
    public const int RankTwo = DdzCards.RankTwo;
    public const int AceOfSpades = RankAce * 4;    // left out
    public const int TwoOfSpades = RankTwo * 4;    // the only 2

    /// <summary>The 48 cards in play.</summary>
    public static readonly IReadOnlyList<int> Pack = Enumerable.Range(0, 52)
        .Where(c => c != AceOfSpades && (c / 4 != RankTwo || c == TwoOfSpades)).ToList();

    public static int Rank(int card) => card / 4;

    public static List<int> ShuffledPack(Random rng)
    {
        var pack = Pack.ToList();
        for (int i = pack.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (pack[i], pack[j]) = (pack[j], pack[i]);
        }
        return pack;
    }

    /// <summary>Highest first, as players hold them.</summary>
    public static List<int> SortForDisplay(IEnumerable<int> cards) => cards.OrderByDescending(c => c).ToList();

    public static string Label(int card) => DdzCards.RankLabel(card) + DdzCards.SuitSymbol(card);

    /// <summary>Test notation: "3S 10H 2S" (S ♠, H ♥, C ♣, D ♦).</summary>
    public static List<int> Parse(string text)
    {
        string[] labels = ["3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K", "A", "2"];
        return text.Split(' ', StringSplitOptions.RemoveEmptyEntries)
            .Select(s => Array.IndexOf(labels, s[..^1]) * 4 + "SHCD".IndexOf(s[^1]))
            .ToList();
    }
}
