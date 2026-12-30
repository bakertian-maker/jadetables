namespace GameWeb.Games.RunFast;

public enum RfLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Run Fast.
/// <list type="bullet">
/// <item><b>Beginner</b> leads its lowest card and, when it must beat a play, uses the cheapest play that does.</item>
/// <item><b>Medium</b> plans its hand into as few plays as it can (straights, pairs in a row, three with
/// two, planes), leads plays that keep the plan short, keeps 2♠, aces and bombs for later, and plays to
/// stop a player who is close to going out.</item>
/// <item><b>Difficult</b> also counts the cards still out: it knows which of its plays nobody can beat and
/// uses them to keep the lead on the way out. It then plays its best few choices to the end on many random deals
/// of the cards it can't see (<see cref="RfExpert"/>).</item>
/// </list>
/// It never looks at other players' cards. When it can beat the last play it must (as the rules say),
/// so its only choice then is which play.
/// </summary>
public static class RfBot
{
    public static RfAction Decide(RfGame g, int seat, RfLevel level = RfLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        if (g.Phase != RfPhase.Playing) return new RfAction(RfActionType.Ready);
        if (g.CurrentSeat != seat) return new RfAction(RfActionType.Pass);
        var hand = g.Hands[seat];
        bool leading = g.LastCombo is null;
        var candidates = (leading ? AllLeads(hand) : RfCombos.Beating(hand, g.LastCombo!))
            .Where(p => g.CheckPlay(seat, p.Cards) is not null).ToList();
        if (candidates.Count == 0)
        {
            if (!leading) return new RfAction(RfActionType.Pass);
            // Shouldn't happen (a single is always possible), but stay legal.
            var lowest = g.MustPlayThreeOfSpades ? RfCards.ThreeOfSpades : g.NextHasOneCard(seat) ? hand.MaxBy(RfCards.Rank) : hand.MinBy(RfCards.Rank);
            return new RfAction(RfActionType.Play, [lowest]);
        }
        if (candidates.FirstOrDefault(p => p.Cards.Count == hand.Count) is { } finish) return Play(finish);
        return level == RfLevel.Beginner ? Beginner(candidates, leading) : Planned(g, seat, candidates, leading, level, rng);
    }

    /// <summary>Every lead, including going out with three and fewer than two cards.</summary>
    static List<RfCombo> AllLeads(IReadOnlyList<int> hand)
    {
        var list = RfCombos.Plays(hand);
        if (RfCombos.Read(hand, lastCards: true) is { } all) list.Add(all);
        return list;
    }

    static RfAction Play(RfCombo p) => new(RfActionType.Play, p.Cards);

    static RfAction Beginner(List<RfCombo> candidates, bool leading)
    {
        if (leading) return Play(candidates.Where(p => p.Kind == RfKind.Single).DefaultIfEmpty(candidates[0]).MinBy(p => p.Key)!);
        return Play(candidates.MinBy(p => (p.IsBomb ? 1000 : 0) + p.Cards.Count * 20 + p.Key)!);
    }

    sealed class Planner
    {
        readonly List<(ulong Mask, double Cost)>[] _byLowCard = new List<(ulong, double)>[52];
        readonly Dictionary<ulong, double> _memo = [];

        public Planner(IReadOnlyList<int> hand, Func<RfCombo, double> control)
        {
            for (int c = 0; c < 52; c++) _byLowCard[c] = [];
            foreach (var p in RfCombos.Plays(hand))
                _byLowCard[p.Cards.Min()].Add((MaskOf(p.Cards), 1.0 - control(p)));
        }

        public static ulong MaskOf(IEnumerable<int> cards)
        {
            ulong m = 0;
            foreach (var c in cards) m |= 1UL << c;
            return m;
        }

        public double Cost(ulong mask)
        {
            if (mask == 0) return 0;
            if (_memo.TryGetValue(mask, out var known)) return known;
            int low = System.Numerics.BitOperations.TrailingZeroCount(mask);
            double best = double.MaxValue;
            foreach (var (playMask, cost) in _byLowCard[low])
                if ((playMask & mask) == playMask) best = Math.Min(best, cost + Cost(mask & ~playMask));
            // A card that only fits in plays needing more cards than are left still has to go somehow: as a single.
            if (best == double.MaxValue) best = 1 + Cost(mask & ~(1UL << low));
            return _memo[mask] = best;
        }
    }

    static double StaticControl(RfCombo p) => p.Kind switch
    {
        RfKind.Bomb => 1.0,
        RfKind.Single => p.Key switch { RfCards.RankTwo => 0.9, RfCards.RankAce => 0.5, 10 => 0.25, 9 => 0.1, _ => 0 },
        RfKind.Pair => p.Key switch { RfCards.RankTwo => 1, RfCards.RankAce => 0.65, 10 => 0.35, 9 => 0.15, _ => 0 },
        RfKind.TripleWithTwo => 0.2 + 0.05 * p.Key,
        RfKind.Plane => 0.7,
        RfKind.Straight => Math.Min(0.95, 0.15 + 0.07 * (p.Length - 5) + 0.25 * p.Key / 11.0),
        RfKind.PairRun => Math.Min(0.9, 0.15 + 0.1 * (p.Length - 2) + 0.25 * p.Key / 11.0),
        _ => 0,
    };

    /// <summary>The strongest play of each kind and length that the unseen cards could make: enough to tell whether a play can be beaten.</summary>
    internal sealed class Outstanding(IReadOnlyList<int> unseen)
    {
        readonly List<RfCombo> _strongest = AllLeads(unseen).GroupBy(p => (p.Kind, p.Length)).Select(g => g.MaxBy(p => p.Key)!).ToList();

        /// <summary>Nobody can beat this play.</summary>
        public bool IsSure(RfCombo p) => !_strongest.Any(s => s.Beats(p));
    }

    /// <summary>Options the Difficult player's look-ahead compares.</summary>
    const int Shortlist = 10;

    static RfAction Planned(RfGame g, int seat, List<RfCombo> candidates, bool leading, RfLevel level, Random rng)
    {
        var hand = g.Hands[seat];
        bool difficult = level == RfLevel.Difficult;
        Outstanding? outstanding = null;
        bool IsSure(RfCombo p) => outstanding!.IsSure(p);
        Func<RfCombo, double> control = StaticControl;
        if (difficult)
        {
            var seen = new HashSet<int>(g.Played.Concat(hand));
            outstanding = new Outstanding(RfCards.Pack.Where(c => !seen.Contains(c)).ToList());
            control = p => IsSure(p) ? 1.0 : StaticControl(p) * 0.85;
        }
        var planner = new Planner(hand, control);
        ulong all = Planner.MaskOf(hand);
        double baseCost = planner.Cost(all);
        double After(RfCombo p) => planner.Cost(all & ~Planner.MaskOf(p.Cards));
        var opponents = Enumerable.Range(0, RfGame.Players).Where(s => s != seat).ToList();
        int minOpp = opponents.Min(s => g.Hands[s].Count);
        double early = Math.Clamp((minOpp - 3) / 8.0, 0, 1);

        if (leading)
        {
            if (difficult && baseCost <= 1.05)
            {
                var sure = candidates.Where(IsSure).OrderByDescending(p => p.Cards.Count).FirstOrDefault(p => After(p) <= baseCost + 1e-9);
                if (sure is not null) return Play(sure);
            }
            double Danger(RfCombo p)
            {
                double d = 0;
                foreach (var s in opponents)
                {
                    int n = g.Hands[s].Count;
                    if (n > (difficult ? 3 : 2)) continue;
                    if (p.Cards.Count == n || (p.Cards.Count == 1 && n <= 2) || (p.Cards.Count == 2 && n == 2))
                        d += difficult && IsSure(p) ? 0 : 0.8 + 0.05 * p.Key;
                }
                return d;
            }
            var leads = candidates.OrderBy(p => After(p) + Danger(p) + 0.003 * p.Key - 0.04 * p.Cards.Count + (p.IsBomb ? 0.4 * early : 0));
            return Play(difficult ? RfExpert.Choose(g, seat, leads.Take(Shortlist).ToList(), rng) : leads.First());
        }

        // Following: the rules make us play if we can, so pick the play that keeps the hand's plan cheapest.
        // Early on, prefer not to spend 2♠, aces and bombs if something cheaper also beats it.
        double hold = (minOpp <= 3 ? 0 : 0.6) * early;
        var answers = candidates.OrderBy(p => After(p) + control(p) * hold + 0.001 * p.Key);
        return Play(difficult ? RfExpert.Choose(g, seat, answers.Take(Shortlist).ToList(), rng) : answers.First());
    }
}
