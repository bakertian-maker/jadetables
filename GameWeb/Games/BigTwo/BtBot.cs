namespace GameWeb.Games.BigTwo;

public enum BtLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Big Two.
/// <list type="bullet">
/// <item><b>Beginner</b> leads its lowest card (now and then a pair), beats a play with the cheapest
/// thing that fits even if that breaks up its hand, and passes now and then for no reason.</item>
/// <item><b>Medium</b> plans its hand: it splits it into as few plays as it can (five-card hands, then
/// pairs and triples), counting high cards like 2s as plays that usually win. It leads and follows
/// with plays that keep that plan short, keeps its 2s and aces for later, and fights hard when
/// someone has two cards or fewer left.</item>
/// <item><b>Difficult</b> also counts the cards still out: it knows which of its plays nobody can
/// beat, uses them to keep the lead on the way out, avoids leading what a player close to going out
/// can follow, and starts fighting earlier. Before it plays, it tries its best few choices out on many
/// random deals of the cards it can't see (<see cref="BtExpert"/>).</item>
/// </list>
/// It never looks at other players' cards: only its own hand, the cards played and how many each holds.
/// </summary>
public static class BtBot
{
    public static BtAction Decide(BtGame g, int seat, BtLevel level = BtLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        if (g.Phase != BtPhase.Playing) return new BtAction(BtActionType.Ready);
        if (g.CurrentSeat != seat) return new BtAction(BtActionType.Pass);
        var hand = g.Hands[seat];
        bool leading = g.LastCombo is null;

        bool low = g.Settings.LowStraights;
        var candidates = (leading ? BtCombos.Plays(hand, low) : BtCombos.Beating(hand, g.LastCombo!, low))
            .Where(p => g.CheckPlay(seat, p.Cards) is not null)
            .ToList();
        if (candidates.Count == 0) return leading ? g.AutoAction(seat) : new BtAction(BtActionType.Pass);
        if (candidates.FirstOrDefault(p => p.Cards.Count == hand.Count) is { } finish) return Play(finish);

        return level == BtLevel.Beginner
            ? Beginner(g, seat, candidates, leading, rng)
            : Planned(g, seat, candidates, leading, level, rng);
    }

    static BtAction Play(BtCombo p) => new(BtActionType.Play, p.Cards);

    static int MinOpponentCards(BtGame g, int seat) =>
        Enumerable.Range(0, BtGame.Players).Where(s => s != seat).Min(s => g.Hands[s].Count);

    // ------------------------------------------------------------------ beginner

    static BtAction Beginner(BtGame g, int seat, List<BtCombo> candidates, bool leading, Random rng)
    {
        if (leading)
        {
            int lowest = g.Hands[seat].MinBy(BtCards.Power);
            var withLowest = candidates.Where(p => p.Cards.Contains(lowest) && p.Cards.Count <= 2).ToList();
            var pick = withLowest.Count > 0 && rng.NextDouble() < 0.3 && withLowest.Any(p => p.Kind == BtKind.Pair)
                ? withLowest.First(p => p.Kind == BtKind.Pair)
                : candidates.Where(p => p.Kind == BtKind.Single).DefaultIfEmpty(candidates[0]).MinBy(p => p.Key)!;
            return Play(pick);
        }
        if (MinOpponentCards(g, seat) > 2 && rng.NextDouble() < 0.2) return new BtAction(BtActionType.Pass);
        return Play(candidates.MinBy(p => (int)p.Kind * 100 + p.Key)!);
    }

    // ------------------------------------------------------------------ planning

    /// <summary>Plans for one hand: every play it holds, as bit masks, and the best plan cost of each part of it.</summary>
    internal sealed class Planner
    {
        readonly List<(ulong Mask, double Cost, BtCombo Play)>[] _byLowCard = new List<(ulong, double, BtCombo)>[BtCards.Count];
        readonly Dictionary<ulong, (double Cost, ulong First, BtCombo? Play)> _memo = [];

        public Planner(IReadOnlyList<int> hand, Func<BtCombo, double> control, bool lowStraights = false)
        {
            for (int c = 0; c < BtCards.Count; c++) _byLowCard[c] = [];
            foreach (var p in BtCombos.Plays(hand, lowStraights))
            {
                int low = p.Cards.MinBy(BtCards.Power);
                _byLowCard[low].Add((MaskOf(p.Cards), 1.0 - control(p), p));
            }
        }

        /// <summary>
        /// The cheapest way to play out these cards: each play costs 1 less its control (how likely
        /// it is to win its trick and give back the lead).
        /// </summary>
        public double Cost(ulong mask) => Solve(mask).Cost;

        /// <summary>The plays of that cheapest way.</summary>
        public IEnumerable<BtCombo> Best(ulong mask)
        {
            while (mask != 0)
            {
                var (_, first, play) = Solve(mask);
                yield return play!;
                mask &= ~first;
            }
        }

        (double Cost, ulong First, BtCombo? Play) Solve(ulong mask)
        {
            if (mask == 0) return default;
            if (_memo.TryGetValue(mask, out var known)) return known;
            // The lowest card has to go in some play: try each play it starts.
            int low = -1, lowPower = int.MaxValue;
            for (ulong m = mask; m != 0; m &= m - 1)
            {
                int c = System.Numerics.BitOperations.TrailingZeroCount(m);
                if (BtCards.Power(c) < lowPower) { lowPower = BtCards.Power(c); low = c; }
            }
            (double Cost, ulong First, BtCombo? Play) best = (double.MaxValue, 0, null);
            foreach (var (playMask, playCost, play) in _byLowCard[low])
            {
                if ((playMask & mask) != playMask) continue;
                double cost = playCost + Cost(mask & ~playMask);
                if (cost < best.Cost) best = (cost, playMask, play);
            }
            return _memo[mask] = best;
        }
    }

    internal static ulong MaskOf(IEnumerable<int> cards)
    {
        ulong m = 0;
        foreach (var c in cards) m |= 1UL << c;
        return m;
    }

    /// <summary>How likely a play is to win its trick, judged by rank alone (Medium).</summary>
    internal static double StaticControl(BtCombo p) => p.Kind switch
    {
        BtKind.Single => BtCards.Rank(p.Cards[0]) switch
        {
            BtCards.RankTwo => 0.6 + 0.1 * BtCards.SuitRank(p.Cards[0]) + (BtCards.SuitRank(p.Cards[0]) == 3 ? 0.1 : 0),
            BtCards.RankAce => 0.35,
            10 => 0.15,
            _ => 0,
        },
        BtKind.Pair => BtCards.Rank(p.Cards[0]) switch { BtCards.RankTwo => 0.9, BtCards.RankAce => 0.5, 10 => 0.25, 9 => 0.1, _ => 0 },
        BtKind.Triple => 0.3 + 0.04 * p.Key,
        _ => FiveControl(p.Kind, p.Key),
    };

    internal static double FiveControl(BtKind kind, int key) => kind switch
    {
        BtKind.Straight => 0.1 + 0.2 * key / 47.0,
        BtKind.Flush => 0.35 + 0.15 * key / 51.0,
        BtKind.FullHouse => 0.5 + 0.02 * key,
        BtKind.FourOfAKind => 0.85,
        _ => 1.0,
    };

    /// <summary>The strongest play of each size the other players could still hold (Difficult).</summary>
    sealed class Outstanding
    {
        public BtCombo? Single, Pair, Triple, Five;

        public Outstanding(IEnumerable<int> unseen, bool lowStraights)
        {
            var cards = unseen.ToList();
            var byRank = cards.GroupBy(BtCards.Rank).ToDictionary(g => g.Key, g => g.OrderBy(BtCards.Power).ToList());
            if (cards.Count > 0) Single = BtCombos.Read([cards.MaxBy(BtCards.Power)]);
            var pairRank = byRank.Where(kv => kv.Value.Count >= 2).Select(kv => kv.Key).DefaultIfEmpty(-1).Max();
            if (pairRank >= 0) Pair = BtCombos.Read(byRank[pairRank].TakeLast(2).ToList());
            var tripleRank = byRank.Where(kv => kv.Value.Count >= 3).Select(kv => kv.Key).DefaultIfEmpty(-1).Max();
            if (tripleRank >= 0) Triple = BtCombos.Read(byRank[tripleRank].Take(3).ToList());
            Five = BestFive(cards, byRank, lowStraights);
        }

        /// <summary>Walks the five-card kinds from the top and stops at the first one these cards can make.</summary>
        static BtCombo? BestFive(List<int> cards, Dictionary<int, List<int>> byRank, bool lowStraights)
        {
            if (cards.Count < 5) return null;
            BtCombo? best = null;
            void Consider(BtCombo? c) { if (c is not null && (best is null || c.Beats(best))) best = c; }

            foreach (var suit in cards.GroupBy(BtCards.Suit))
            {
                var ranks = suit.ToDictionary(BtCards.Rank);
                foreach (var straight in BtCombos.Straights(lowStraights))
                    if (straight.All(ranks.ContainsKey))
                        Consider(BtCombos.Read(straight.Select(r => ranks[r]).ToList(), lowStraights));
            }
            if (best is not null) return best;

            var others = cards.OrderBy(BtCards.Power).ToList();
            foreach (var (rank, list) in byRank.Where(kv => kv.Value.Count == 4))
                Consider(BtCombos.Read([.. list, others.First(c => BtCards.Rank(c) != rank)]));
            if (best is not null) return best;

            foreach (var (rank, list) in byRank.Where(kv => kv.Value.Count >= 3))
                if (byRank.FirstOrDefault(kv => kv.Key != rank && kv.Value.Count >= 2) is { Value: { } pair })
                    Consider(BtCombos.Read([.. list.Take(3), .. pair.Take(2)]));
            if (best is not null) return best;

            foreach (var suit in cards.GroupBy(BtCards.Suit).Where(g => g.Count() >= 5))
                Consider(BtCombos.Read(suit.OrderByDescending(BtCards.Power).Take(5).ToList()));
            if (best is not null) return best;

            foreach (var straight in BtCombos.Straights(lowStraights))
                if (straight.All(byRank.ContainsKey))
                    Consider(BtCombos.Read(straight.Select(r => byRank[r][^1]).ToList(), lowStraights));
            return best;
        }

        public bool IsSure(BtCombo p)
        {
            var top = p.Cards.Count switch { 1 => Single, 2 => Pair, 3 => Triple, _ => Five };
            return top is null || p.Beats(top);
        }
    }

    /// <summary>Options the Difficult player's look-ahead compares.</summary>
    const int Shortlist = 8;

    static BtAction Planned(BtGame g, int seat, List<BtCombo> candidates, bool leading, BtLevel level, Random rng)
    {
        var hand = g.Hands[seat];
        bool difficult = level == BtLevel.Difficult;
        Outstanding? outstanding = null;
        Func<BtCombo, double> control = StaticControl;
        if (difficult)
        {
            var seen = new HashSet<int>(g.Played.Concat(hand));
            outstanding = new Outstanding(Enumerable.Range(0, BtCards.Count).Where(c => !seen.Contains(c)), g.Settings.LowStraights);
            control = p => outstanding.IsSure(p) ? 1.0 : StaticControl(p) * 0.85;
        }
        var planner = new Planner(hand, control, g.Settings.LowStraights);
        ulong all = MaskOf(hand);
        double baseCost = planner.Cost(all);
        double After(BtCombo p) => planner.Cost(all & ~MaskOf(p.Cards));

        var opponents = Enumerable.Range(0, BtGame.Players).Where(s => s != seat).ToList();
        int minOpp = opponents.Min(s => g.Hands[s].Count);
        // Early in a deal (1) the bot saves its strong cards; as an opponent nears going out (0) it gets
        // rid of cards instead, since every card left in hand costs points.
        double early = Math.Clamp((minOpp - 3) / 7.0, 0, 1);
        double dump = 0.07 * (1 - early);

        if (leading)
        {
            // Nearly out: lead what nobody can beat, keeping the lead until the last play.
            if (difficult && baseCost <= 1.05)
            {
                var sure = candidates.Where(outstanding!.IsSure).OrderByDescending(p => p.Cards.Count)
                    .FirstOrDefault(p => After(p) <= baseCost + 1e-9);
                if (sure is not null) return Play(sure);
            }
            double Danger(BtCombo p)
            {
                // A play an opponent close to going out could follow with their last cards.
                double d = 0;
                foreach (var s in opponents)
                {
                    int n = g.Hands[s].Count;
                    if (n > (difficult ? 3 : 2)) continue;
                    if (p.Cards.Count == n || (p.Cards.Count == 1 && n <= 2) || (p.Cards.Count == 2 && n == 3))
                        d += difficult && outstanding!.IsSure(p) ? 0 : 0.7 + 0.04 * Math.Min(p.Key, 12);
                }
                return d;
            }
            var leads = candidates.OrderBy(p => After(p) + Danger(p) + 0.002 * p.Key - (0.03 + dump) * p.Cards.Count);
            return Play(difficult ? BtExpert.Choose(g, seat, leads.Take(Shortlist).ToList(), rng)! : leads.First());
        }

        // Following.
        var last = g.LastCombo!;
        int lastCards = g.Hands[g.LastSeat].Count;
        bool urgent = difficult
            ? minOpp <= 3 || lastCards <= 4
            : minOpp <= 2;
        // Spending a strong play early gives up a later trick; when someone is close to going out, that no longer matters.
        double hold = urgent ? 0 : (difficult ? 0.5 : 0.6) * early;
        double margin = urgent ? -2.0 : 0.15 * early - 0.6 * (1 - early);
        double Value(BtCombo p) => After(p) + control(p) * hold - dump * p.Cards.Count;
        var best = candidates.MinBy(p => Value(p) + 0.001 * p.Key)!;
        double value = Value(best);
        bool play = value < baseCost - margin;
        if (difficult)
        {
            // What the rules above advise comes first, then passing and the next best plays.
            var options = candidates.OrderBy(p => Value(p) + 0.001 * p.Key).Take(Shortlist - 1).ToList<BtCombo?>();
            options.Insert(play ? 1 : 0, null);
            return BtExpert.Choose(g, seat, options, rng) is { } choice ? Play(choice) : new BtAction(BtActionType.Pass);
        }
        return play ? Play(best) : new BtAction(BtActionType.Pass);
    }
}
