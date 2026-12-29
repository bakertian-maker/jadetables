namespace GameWeb.Games.Mahjong;

/// <summary>The mistakes that make a level easier. No level ever misses a win.</summary>
public static class MjSlips
{
    /// <summary>How often the easier levels of the Taiwanese and Sichuan games play carelessly; Difficult never does.</summary>
    public static double Rate(MjLevel level) => level switch
    {
        MjLevel.Beginner => 0.5,
        MjLevel.Medium => 0.18,
        _ => 0,
    };

    public static bool MissesClaim(double rate, Random rng) => rate > 0 && rng.NextDouble() < rate;

    /// <summary>
    /// A careless discard: any tile that doesn't obviously spoil the hand, without counting how many tiles would
    /// help; one time in four the hand takes a step back. Null means the tile should be chosen with care.
    /// </summary>
    public static int? CarelessDiscard(double rate, IEnumerable<int> allowed, IReadOnlyList<int> hand, Func<int[], int> shanten, Random rng)
    {
        double roll = rate > 0 ? rng.NextDouble() : 1;
        if (roll >= rate) return null;
        var counts = Tiles.ToCounts(hand);
        var after = allowed.Distinct().ToDictionary(t => t, t =>
        {
            counts[t]--;
            int s = shanten(counts);
            counts[t]++;
            return s;
        });
        int limit = after.Values.Min() + (roll < rate / 4 ? 1 : 0);
        var choice = after.Keys.Where(t => after[t] <= limit).ToList();
        return choice[rng.Next(choice.Count)];
    }
}
