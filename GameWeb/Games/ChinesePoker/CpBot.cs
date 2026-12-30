using System.Numerics;

namespace GameWeb.Games.ChinesePoker;

public enum CpLevel : byte { Beginner = 0, Medium = 1, Difficult = 2 }

/// <summary>
/// The computer players. There are 72,072 ways to split 13 cards into rows of 3, 5 and 5; every one is looked at.
/// <list type="bullet">
/// <item>Beginner builds the strongest back it can, then the strongest middle, and takes what is left in front.</item>
/// <item>Medium balances the rows, but often misjudges which combination of hands is best.</item>
/// <item>Difficult maximises expected points: strong-hand points, and the points for winning or losing all three.</item>
/// </list>
/// "Expects" comes from <see cref="Typical"/>: how strong each row usually is when good players arrange it.
/// None of them sees another player's cards.
/// </summary>
public static partial class CpBot
{
    /// <summary>Every split as bit masks over the 13 cards.</summary>
    static readonly (ushort Front, ushort Middle, ushort Back)[] Splits = AllSplits();

    static (ushort, ushort, ushort)[] AllSplits()
    {
        const int all = (1 << 13) - 1;
        var fives = Enumerable.Range(0, all + 1).Where(m => BitOperations.PopCount((uint)m) == 5).ToArray();
        return (from back in fives from middle in fives where (back & middle) == 0
                select ((ushort)(all & ~back & ~middle), (ushort)middle, (ushort)back)).ToArray();
    }

    public static CpAction Decide(CpGame g, int seat, CpLevel level)
    {
        if (g.Phase == CpPhase.Showdown) return new CpAction(CpActionType.Ready);
        if (g.Specials[seat] != CpSpecial.None && (level != CpLevel.Difficult || WorthDeclaring(g.Hands[seat], g.Specials[seat])))
            return new CpAction(CpActionType.Declare);
        return new CpAction(CpActionType.Confirm, Arrange(g.Hands[seat], level));
    }

    /// <summary>
    /// Is declaring this special hand likely to earn more than arranging the cards? Almost always, but with something
    /// like four of a kind in the middle the rows can be worth more.
    /// </summary>
    public static bool WorthDeclaring(IReadOnlyList<int> hand, CpSpecial special)
    {
        var rows = Ranked(hand, CpLevel.Difficult, 0, Random.Shared);
        return rows.Count == 0 || rows[0].Score <= CpHands.SpecialPoints(special);
    }

    /// <summary>How far Medium can misjudge a combination, in rows won.</summary>
    internal static double MediumError = 1.3;

    public static CpLayout Arrange(IReadOnlyList<int> hand, CpLevel level, Random? rng = null) =>
        Best(hand, level, 1, level == CpLevel.Medium ? MediumError : 0, rng ?? Random.Shared)[0];

    /// <summary>
    /// Up to three good arrangements for the "Arrange for me" button, best first, each with a different
    /// combination of hands. The first is what the Difficult player would do.
    /// </summary>
    public static IReadOnlyList<CpLayout> Suggest(IReadOnlyList<int> hand) => Best(hand, CpLevel.Difficult, 3, 0, Random.Shared);

    static List<CpLayout> Best(IReadOnlyList<int> hand, CpLevel level, int count, double error, Random rng) =>
        Ranked(hand, level, error, rng).Take(count).Select(x =>
        {
            var (front, middle, back) = Splits[x.Split];
            return new CpLayout(CpHands.SortForRow(Cards(hand, front)), CpHands.SortForRow(Cards(hand, middle)), CpHands.SortForRow(Cards(hand, back)));
        }).ToList();

    /// <summary>The best split for each combination of kinds, best first.</summary>
    static List<(double Score, int Split)> Ranked(IReadOnlyList<int> hand, CpLevel level, double error, Random rng)
    {
        var values = new int[1 << 13];
        var chance = new double[3][];
        for (int row = 0; row < 3; row++) chance[row] = new double[1 << 13];
        for (int mask = 0; mask < values.Length; mask++)
        {
            int size = BitOperations.PopCount((uint)mask);
            if (size is not (3 or 5)) continue;
            values[mask] = CpHands.Value(Cards(hand, mask));
            if (level == CpLevel.Beginner) continue;
            if (size == 3) chance[0][mask] = Chance(0, values[mask]);
            else
            {
                chance[1][mask] = Chance(1, values[mask]);
                chance[2][mask] = Chance(2, values[mask]);
            }
        }

        // One for each combination of kinds, so suggestions differ in more than a kicker.
        var best = new Dictionary<int, (double Score, int Split)>();
        for (int i = 0; i < Splits.Length; i++)
        {
            var (front, middle, back) = Splits[i];
            int f = values[front], m = values[middle], b = values[back];
            if (f > m || m > b) continue;
            double score = level switch
            {
                CpLevel.Beginner => b * 1e10 + m * 100.0 + f / 1e6,
                CpLevel.Medium => chance[0][front] + chance[1][middle] + chance[2][back],
                _ => ExpectedPoints(f, m, b, chance[0][front], chance[1][middle], chance[2][back]),
            };
            int key = (f >> 20) << 8 | (m >> 20) << 4 | b >> 20;
            if (!best.TryGetValue(key, out var old) || score > old.Score) best[key] = (score, i);
        }
        return best.Values.OrderByDescending(x => x.Score + error * rng.NextDouble()).ToList();
    }

    static List<int> Cards(IReadOnlyList<int> hand, int mask)
    {
        var cards = new List<int>(5);
        for (int i = 0; i < hand.Count; i++)
            if ((mask >> i & 1) != 0) cards.Add(hand[i]);
        return cards;
    }

    /// <summary>Expected points against one opponent, treating their rows as independent of each other.</summary>
    static double ExpectedPoints(int f, int m, int b, double pf, double pm, double pb) =>
        pf * CpHands.RowPoints(0, f) - (1 - pf) * AverageLoss[0]
        + pm * CpHands.RowPoints(1, m) - (1 - pm) * AverageLoss[1]
        + pb * CpHands.RowPoints(2, b) - (1 - pb) * AverageLoss[2]
        + CpGame.SweepBonus * (pf * pm * pb - (1 - pf) * (1 - pm) * (1 - pb));

    /// <summary>The chance that this value wins its row against a typical opponent (a tie counts as half).</summary>
    static double Chance(int row, int value)
    {
        var typical = Typical[row];
        int below = LowerBound(typical, value), upTo = LowerBound(typical, value + 1);
        if (upTo > below) return (below + upTo) / 2.0 / typical.Length;
        // Between two entries: place it by strength, so better cards always count for something.
        double low = below == 0 ? 0 : typical[below - 1], high = below == typical.Length ? 10 << 20 : typical[below];
        double share = high > low ? (value - low) / (high - low) : 0;
        return Math.Clamp((below - 0.5 + share) / typical.Length, 0, 1);
    }

    static int LowerBound(int[] sorted, int value)
    {
        int low = 0, high = sorted.Length;
        while (low < high)
        {
            int mid = (low + high) / 2;
            if (sorted[mid] < value) low = mid + 1;
            else high = mid;
        }
        return low;
    }
}
