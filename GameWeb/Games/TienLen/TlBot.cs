namespace GameWeb.Games.TienLen;

public enum TlLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Tiến lên.
/// <list type="bullet">
/// <item><b>Beginner</b> leads its lowest card (now and then a pair or a straight), beats a play with the
/// cheapest thing that fits, and passes now and then for no reason.</item>
/// <item><b>Medium</b> plans its hand: it splits it into as few plays as it can (long straights and runs
/// of pairs, then pairs and triples), counting 2s and bombs as plays that usually win. It keeps its 2s
/// for later but won't be left holding them, chops 2s with bombs when it can, and fights hard when
/// someone is close to going out.</item>
/// <item><b>Difficult</b> also counts the cards still out: it knows which of its plays nobody can beat,
/// uses them to keep the lead on the way out, and avoids leading what a player close to going out can follow.
/// It then plays its best few choices to the end on many random deals of the cards it can't see (<see cref="TlExpert"/>).</item>
/// </list>
/// It never looks at other players' cards: only its own hand, the cards played and how many each holds.
/// </summary>
public static class TlBot
{
    public static TlAction Decide(TlGame g, int seat, TlLevel level = TlLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        if (g.Phase != TlPhase.Playing) return new TlAction(TlActionType.Ready);
        if (g.CurrentSeat != seat) return new TlAction(TlActionType.Pass);
        var hand = g.Hands[seat];
        bool leading = g.LastCombo is null;

        var candidates = (leading ? TlCombos.Plays(hand) : TlCombos.Beating(hand, g.LastCombo!))
            .Where(p => g.CheckPlay(seat, p.Cards) is not null)
            .ToList();
        if (candidates.Count == 0) return leading ? g.AutoAction(seat) : new TlAction(TlActionType.Pass);
        if (candidates.FirstOrDefault(p => p.Cards.Count == hand.Count) is { } finish) return Play(finish);

        return level == TlLevel.Beginner
            ? Beginner(g, seat, candidates, leading, rng)
            : Planned(g, seat, candidates, leading, level, rng);
    }

    static TlAction Play(TlCombo p) => new(TlActionType.Play, p.Cards);

    static List<int> Opponents(TlGame g, int seat) =>
        Enumerable.Range(0, TlGame.Players).Where(s => s != seat && !g.IsOut(s)).ToList();

    // ------------------------------------------------------------------ beginner

    static TlAction Beginner(TlGame g, int seat, List<TlCombo> candidates, bool leading, Random rng)
    {
        if (leading)
        {
            int lowest = g.Hands[seat].MinBy(TlCards.Power);
            var withLowest = candidates.Where(p => p.Cards.Contains(lowest) && !p.IsBomb).ToList();
            var pick = rng.NextDouble() < 0.35 && withLowest.Count > 1
                ? withLowest.MaxBy(p => p.Cards.Count)!
                : candidates.Where(p => p.Kind == TlKind.Single).DefaultIfEmpty(candidates[0]).MinBy(p => p.Key)!;
            return Play(pick);
        }
        var opponents = Opponents(g, seat);
        if (opponents.Count > 0 && opponents.Min(s => g.Hands[s].Count) > 2 && rng.NextDouble() < 0.2)
            return new TlAction(TlActionType.Pass);
        return Play(candidates.MinBy(p => (p.IsBomb ? 1000 : 0) + (int)p.Kind * 60 + p.Key)!);
    }

    // ------------------------------------------------------------------ planning

    /// <summary>Plans for one hand: every play it holds, as bit masks, and the best plan cost of each part of it.</summary>
    sealed class Planner
    {
        readonly List<(ulong Mask, double Cost)>[] _byLowCard = new List<(ulong, double)>[TlCards.Count];
        readonly Dictionary<ulong, double> _memo = [];

        public Planner(IReadOnlyList<int> hand, Func<TlCombo, double> control)
        {
            for (int c = 0; c < TlCards.Count; c++) _byLowCard[c] = [];
            foreach (var p in TlCombos.Plays(hand))
            {
                int low = p.Cards.MinBy(TlCards.Power);
                _byLowCard[low].Add((MaskOf(p.Cards), 1.0 - control(p)));
            }
        }

        public static ulong MaskOf(IEnumerable<int> cards)
        {
            ulong m = 0;
            foreach (var c in cards) m |= 1UL << c;
            return m;
        }

        /// <summary>The cheapest way to play out these cards: each play costs 1 less its control.</summary>
        public double Cost(ulong mask)
        {
            if (mask == 0) return 0;
            if (_memo.TryGetValue(mask, out var known)) return known;
            int low = -1, lowPower = int.MaxValue;
            for (ulong m = mask; m != 0; m &= m - 1)
            {
                int c = System.Numerics.BitOperations.TrailingZeroCount(m);
                if (TlCards.Power(c) < lowPower) { lowPower = TlCards.Power(c); low = c; }
            }
            double best = double.MaxValue;
            foreach (var (playMask, cost) in _byLowCard[low])
                if ((playMask & mask) == playMask)
                    best = Math.Min(best, cost + Cost(mask & ~playMask));
            return _memo[mask] = best;
        }
    }

    /// <summary>How likely a play is to win its trick, judged by rank alone (Medium).</summary>
    static double StaticControl(TlCombo p)
    {
        if (p.IsBomb) return 0.95;
        int topRank = TlCards.Rank(p.Cards.MaxBy(TlCards.Power));
        return p.Kind switch
        {
            TlKind.Single => topRank switch
            {
                TlCards.RankTwo => 0.6 + 0.1 * TlCards.SuitRank(p.Cards[0]),
                TlCards.RankAce => 0.35,
                10 => 0.15,
                _ => 0,
            },
            TlKind.Pair => topRank switch { TlCards.RankTwo => 0.95, TlCards.RankAce => 0.5, 10 => 0.25, 9 => 0.1, _ => 0 },
            TlKind.Triple => 0.3 + 0.05 * topRank,
            TlKind.Straight => Math.Min(0.9, 0.1 + 0.08 * (p.Length - 3) + 0.25 * topRank / 11.0),
            _ => 0.5,   // a run of two pairs can't happen; longer runs are bombs
        };
    }

    /// <summary>The strongest play of each kind and size that the unseen cards could make: enough to tell whether a play can be beaten.</summary>
    internal sealed class Outstanding(IReadOnlyList<int> unseen)
    {
        readonly List<TlCombo> _strongest = TlCombos.Plays(unseen).GroupBy(p => (p.Kind, p.Cards.Count)).Select(g => g.MaxBy(p => p.Key)!).ToList();

        /// <summary>Nobody can beat this play.</summary>
        public bool IsSure(TlCombo p) => !_strongest.Any(s => s.Beats(p));
    }

    /// <summary>Options the Difficult player's look-ahead compares.</summary>
    const int Shortlist = 10;

    static TlAction Planned(TlGame g, int seat, List<TlCombo> candidates, bool leading, TlLevel level, Random rng)
    {
        var hand = g.Hands[seat];
        bool difficult = level == TlLevel.Difficult;
        Outstanding? outstanding = null;
        Func<TlCombo, double> control = StaticControl;
        bool IsSure(TlCombo p) => outstanding!.IsSure(p);
        if (difficult)
        {
            var seen = new HashSet<int>(g.Played.Concat(hand));
            outstanding = new Outstanding(Enumerable.Range(0, TlCards.Count).Where(c => !seen.Contains(c)).ToList());
            control = p => IsSure(p) ? 1.0 : StaticControl(p) * 0.85;
        }
        var planner = new Planner(hand, control);
        ulong all = Planner.MaskOf(hand);
        double baseCost = planner.Cost(all);
        double After(TlCombo p) => planner.Cost(all & ~Planner.MaskOf(p.Cards));

        var opponents = Opponents(g, seat);
        int minOpp = opponents.Count > 0 ? opponents.Min(s => g.Hands[s].Count) : 13;
        // Early in a deal (1) the bot saves its strong cards; as an opponent nears going out (0) it
        // gets rid of them instead, since 2s and bombs left in hand cost points.
        double early = Math.Clamp((minOpp - 3) / 7.0, 0, 1);
        double dump = 0.07 * (1 - early);
        // Not having played yet when someone is about to go out means being frozen: play anything.
        bool freezeRisk = g.CardsPlayed(seat) == 0 && minOpp <= 4;
        double ChopGain(TlCombo p) => g.LastCombo is { } last && p.Chops(last) ? 0.35 * TlGame.ChopValue(last) : 0;
        double Stuck(TlCombo p) => (1 - early) * 0.15 * p.Cards.Count(TlCards.IsTwo);

        if (leading)
        {
            // Nearly out: lead what nobody can beat, keeping the lead until the last play.
            if (difficult && baseCost <= 1.05)
            {
                var sure = candidates.Where(IsSure).OrderByDescending(p => p.Cards.Count)
                    .FirstOrDefault(p => After(p) <= baseCost + 1e-9);
                if (sure is not null) return Play(sure);
            }
            double Danger(TlCombo p)
            {
                // A play an opponent close to going out could follow with their last cards.
                double d = 0;
                foreach (var s in opponents)
                {
                    int n = g.Hands[s].Count;
                    if (n > (difficult ? 3 : 2)) continue;
                    if (p.Cards.Count == n || (p.Cards.Count == 1 && n <= 2) || (p.Cards.Count == 2 && n == 3))
                        d += difficult && IsSure(p) ? 0 : 0.7 + 0.04 * Math.Min(p.Key, 12);
                }
                return d;
            }
            var leads = candidates
                .OrderBy(p => After(p) + Danger(p) + 0.002 * p.Key - (0.03 + dump) * p.Cards.Count + (p.IsBomb ? 0.3 : 0) - Stuck(p));
            return Play(difficult ? TlExpert.Choose(g, seat, leads.Take(Shortlist).ToList(), rng)! : leads.First());
        }

        // Following.
        int lastCards = g.Hands[g.LastSeat].Count;
        bool urgent = freezeRisk || (difficult ? minOpp <= 3 || lastCards <= 4 : minOpp <= 2);
        double hold = urgent ? 0 : (difficult ? 0.5 : 0.6) * early;
        double margin = urgent ? -2.0 : 0.15 * early - 0.6 * (1 - early);
        double Value(TlCombo p) => After(p) + control(p) * hold - dump * p.Cards.Count - ChopGain(p) - Stuck(p);
        var best = candidates.MinBy(p => Value(p) + 0.001 * p.Key)!;
        bool play = Value(best) < baseCost - margin;
        if (difficult)
        {
            // What the rules above advise comes first, then passing and the next best plays.
            var options = candidates.OrderBy(p => Value(p) + 0.001 * p.Key).Take(Shortlist - 1).ToList<TlCombo?>();
            options.Insert(play ? 1 : 0, null);
            return TlExpert.Choose(g, seat, options, rng) is { } choice ? Play(choice) : new TlAction(TlActionType.Pass);
        }
        return play ? Play(best) : new TlAction(TlActionType.Pass);
    }
}
