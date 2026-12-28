namespace GameWeb.Games.ThreeKingdoms;

public enum TkAwardKind { Tolls, BestCity, BiggestToll, Builder, Dealer, Strategist, Prisoner }

/// <param name="Amount">Money for the tolls; how many for the others.</param>
/// <param name="Space">The city, or where the biggest toll was paid.</param>
/// <param name="Other">Who paid the biggest toll.</param>
public sealed record TkAward(TkAwardKind Kind, int Seat, int Amount, int Space = -1, int Other = -1);

/// <summary>A look back at a finished game: everybody's wealth month by month, and who did what best.</summary>
public sealed record TkSummary(IReadOnlyList<TkMonth> Months, IReadOnlyList<TkAward> Awards)
{
    public static TkSummary Of(TkGame g)
    {
        var log = g.Log;
        var awards = new List<TkAward>();
        var tolls = log.Where(e => e.Kind == TkLogKind.Toll && e.A >= 0).ToList();
        if (tolls.Count > 0)
        {
            var most = tolls.GroupBy(e => e.A).Select(x => (Seat: x.Key, Sum: x.Sum(e => e.C))).MaxBy(x => x.Sum);
            awards.Add(new(TkAwardKind.Tolls, most.Seat, most.Sum));
            // A city that changed hands counts for the lord who earned most there.
            var city = tolls.GroupBy(e => (e.A, e.B)).Select(x => (x.Key.A, x.Key.B, Sum: x.Sum(e => e.C))).MaxBy(x => x.Sum);
            awards.Add(new(TkAwardKind.BestCity, city.A, city.Sum, city.B));
            var big = tolls.MaxBy(e => e.C)!;
            awards.Add(new(TkAwardKind.BiggestToll, big.A, big.C, big.B, big.Seat));
        }
        Most(TkAwardKind.Builder, log.Where(e => e.Kind is TkLogKind.Upgraded or TkLogKind.Constructed).Select(e => e.Seat));
        Most(TkAwardKind.Dealer, log.Where(e => e.Kind == TkLogKind.Traded).SelectMany(e => new[] { e.Seat, e.A }));
        Most(TkAwardKind.Strategist, log.Where(e => e.Kind == TkLogKind.PlayedCard).Select(e => e.Seat));
        Most(TkAwardKind.Prisoner, log.Where(e => e.Kind == TkLogKind.ToDungeon).Select(e => e.Seat));
        return new(g.Months, awards);

        // Only when one lord stands out.
        void Most(TkAwardKind kind, IEnumerable<int> seats)
        {
            var counts = seats.GroupBy(s => s).Select(x => (Seat: x.Key, Count: x.Count())).OrderByDescending(x => x.Count).ToList();
            if (counts.Count > 0 && counts[0].Count > 1 && (counts.Count == 1 || counts[1].Count < counts[0].Count)) awards.Add(new(kind, counts[0].Seat, counts[0].Count));
        }
    }
}

/// <summary>What every seat was worth at the start of a round; the last one is the end of the game.</summary>
public sealed record TkMonth(int Round, IReadOnlyList<int> Wealth);
