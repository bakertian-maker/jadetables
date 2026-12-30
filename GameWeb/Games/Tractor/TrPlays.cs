namespace GameWeb.Games.Tractor;

public enum TrUnitKind { Single, Pair, Tractor }

/// <summary>One part of a play: a single card, a pair (two identical cards), or a tractor (two or more pairs in a row).</summary>
public sealed record TrUnit(TrUnitKind Kind, int Pairs, int TopOrder, IReadOnlyList<int> Cards)
{
    public int Size => Cards.Count;
}

/// <summary>The shape of a play: its units, largest first (tractors by length, then pairs, then singles).</summary>
public sealed record TrShape(IReadOnlyList<TrUnit> Units)
{
    public int Pairs => Units.Sum(u => u.Kind == TrUnitKind.Single ? 0 : u.Pairs);
    public int LongestTractor => Units.Where(u => u.Kind == TrUnitKind.Tractor).Select(u => u.Pairs).DefaultIfEmpty(0).Max();
    public bool IsSingleUnit => Units.Count == 1;

}

/// <summary>Reading plays and checking the rules for leading and following.</summary>
public static class TrPlays
{
    /// <summary>
    /// Breaks cards of one group into units: pairs chained into the longest tractors possible, other
    /// pairs, then singles. Returns null if the cards aren't all of one group.
    /// </summary>
    public static TrShape? Shape(IReadOnlyList<int> cards, TrTrump trump)
    {
        if (cards.Count == 0) return null;
        int group = trump.Group(cards[0]);
        if (cards.Any(c => trump.Group(c) != group)) return null;
        var byFace = cards.GroupBy(TrCards.Face).ToList();
        var pairs = byFace.Where(g => g.Count() == 2).Select(g => g.ToList()).OrderBy(p => trump.Order(p[0])).ToList();
        var singles = byFace.Where(g => g.Count() == 1).Select(g => g.First()).ToList();
        if (byFace.Any(g => g.Count() > 2)) return null;   // only two decks

        var units = new List<TrUnit>();
        // Chain pairs into tractors: walk up by order, picking one pair per order.
        var left = pairs.ToList();
        while (left.Count > 0)
        {
            // Longest run starting from each pair; take the longest (ties: the higher).
            List<List<int>> bestRun = [left[0]];
            foreach (var start in left)
            {
                var run = new List<List<int>> { start };
                int order = trump.Order(start[0]);
                while (left.FirstOrDefault(p => trump.Order(p[0]) == order + 1) is { } next)
                {
                    run.Add(next);
                    order++;
                }
                if (run.Count > bestRun.Count || (run.Count == bestRun.Count && trump.Order(run[^1][0]) > trump.Order(bestRun[^1][0])))
                    bestRun = run;
            }
            foreach (var p in bestRun) left.Remove(p);
            int top = trump.Order(bestRun[^1][0]);
            var unitCards = bestRun.SelectMany(p => p).ToList();
            units.Add(bestRun.Count >= 2
                ? new TrUnit(TrUnitKind.Tractor, bestRun.Count, top, unitCards)
                : new TrUnit(TrUnitKind.Pair, 1, top, unitCards));
        }
        foreach (var s in singles) units.Add(new TrUnit(TrUnitKind.Single, 0, trump.Order(s), [s]));
        units = units.OrderByDescending(u => u.Kind == TrUnitKind.Tractor ? 100 + u.Pairs : (int)u.Kind).ThenByDescending(u => u.TopOrder).ToList();
        return new TrShape(units);
    }

    /// <summary>All pairs (as faces) in these cards.</summary>
    public static int PairCount(IEnumerable<int> cards) => cards.GroupBy(TrCards.Face).Count(g => g.Count() >= 2);

    /// <summary>The longest tractor these cards of one group can make.</summary>
    public static int LongestTractor(IReadOnlyList<int> cards, TrTrump trump) => cards.Count == 0 ? 0 : (Shape(cards, trump)?.LongestTractor ?? 0);

    /// <summary>Could any of these cards (an opponent's hand) beat this unit, in the same group?</summary>
    public static bool CanBeat(IReadOnlyList<int> hand, TrUnit unit, int group, TrTrump trump)
    {
        var same = hand.Where(c => trump.Group(c) == group).ToList();
        switch (unit.Kind)
        {
            case TrUnitKind.Single:
                return same.Any(c => trump.Order(c) > unit.TopOrder);
            case TrUnitKind.Pair:
                return same.GroupBy(TrCards.Face).Any(g => g.Count() == 2 && trump.Order(g.First()) > unit.TopOrder);
            default:
                var shape = Shape(same.GroupBy(TrCards.Face).Where(g => g.Count() == 2).SelectMany(g => g).ToList(), trump);
                return shape is not null && shape.Units.Any(u => u.Kind == TrUnitKind.Tractor && u.Pairs >= unit.Pairs && u.TopOrder > unit.TopOrder);
        }
    }

    /// <summary>
    /// Is this a legal follow to the led cards from this hand? Follow the led group with as many cards
    /// as you can; then, if you have them in that group: a tractor as long as the longest one led, and as
    /// many pairs as were led.
    /// </summary>
    public static bool IsLegalFollow(IReadOnlyList<int> hand, IReadOnlyList<int> play, IReadOnlyList<int> led, TrTrump trump)
    {
        if (play.Count != led.Count || play.Distinct().Count() != play.Count || !play.All(hand.Contains)) return false;
        int group = trump.Group(led[0]);
        var inGroup = hand.Where(c => trump.Group(c) == group).ToList();
        var playIn = play.Where(c => trump.Group(c) == group).ToList();
        int n = led.Count;
        if (inGroup.Count <= n) return playIn.Count == inGroup.Count;   // must play all of them
        if (playIn.Count != n) return false;
        var ledShape = Shape(led, trump)!;
        int needPairs = Math.Min(ledShape.Pairs, PairCount(inGroup));
        if (PairCount(playIn) < needPairs) return false;
        int ledTractor = ledShape.LongestTractor;
        if (ledTractor >= 2 && LongestTractor(inGroup, trump) >= ledTractor && LongestTractor(playIn, trump) < ledTractor) return false;
        return true;
    }

    /// <summary>
    /// Does <paramref name="challenger"/> beat <paramref name="best"/>, the play winning the trick so far,
    /// when <paramref name="led"/> was led? Only a play that can be split into the led shape can win: in the led
    /// group, or all trumps against a plain-suit lead. Equal plays don't beat the earlier one.
    /// </summary>
    public static bool Beats(IReadOnlyList<int> challenger, IReadOnlyList<int> best, IReadOnlyList<int> led, TrTrump trump)
    {
        int ledGroup = trump.Group(led[0]);
        var ledShape = Shape(led, trump)!;
        if (challenger.Count != led.Count || challenger.Any(c => trump.Group(c) != trump.Group(challenger[0]))) return false;
        if (TopAs(challenger, ledShape, trump) is not { } top) return false;
        int group = trump.Group(challenger[0]);
        if (group != ledGroup && group != TrCards.TrumpGroup) return false;
        int bestGroup = trump.Group(best[0]);
        if (group == TrCards.TrumpGroup && bestGroup != TrCards.TrumpGroup) return true;
        if (group != bestGroup) return false;
        return top > TopAs(best, ledShape, trump);
    }

    /// <summary>
    /// Splits cards of one group into the led shape, and gives the highest order its biggest part (the longest
    /// tractor, else a pair, else a single) can have. More pairs than were led do no harm: a pair of trumps is also
    /// two single trumps. Null when the shape doesn't fit.
    /// </summary>
    static int? TopAs(IReadOnlyList<int> cards, TrShape led, TrTrump trump)
    {
        var lengths = led.Units.Where(u => u.Kind != TrUnitKind.Single).Select(u => u.Pairs).OrderDescending().ToList();
        if (lengths.Count == 0) return cards.Max(trump.Order);
        var pairs = new int[16];   // pairs of each order: the trump rank's other suits share one
        foreach (var g in cards.GroupBy(TrCards.Face)) if (g.Count() == 2) pairs[trump.Order(g.First())]++;
        int? Place(int i)
        {
            if (i == lengths.Count) return 0;
            for (int top = pairs.Length - 1; top >= lengths[i] - 1; top--)
            {
                var run = Enumerable.Range(top - lengths[i] + 1, lengths[i]);
                if (run.Any(o => pairs[o] == 0)) continue;
                foreach (int o in run) pairs[o]--;
                bool fits = Place(i + 1) is not null;
                foreach (int o in run) pairs[o]++;
                if (fits) return top;
            }
            return null;
        }
        return Place(0);
    }
}
