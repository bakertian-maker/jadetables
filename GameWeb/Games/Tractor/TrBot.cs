namespace GameWeb.Games.Tractor;

public enum TrLevel { Beginner, Medium, Difficult }

/// <summary>
/// Computer players for Tractor.
/// <list type="bullet">
/// <item><b>Beginner</b> declares on any decent suit, buries its lowest cards, leads its lowest cards and
/// follows low, beating a play now and then.</item>
/// <item><b>Medium</b> declares on a long suit, buries to make voids and keeps its points, leads its sure
/// winners (aces, top pairs and tractors), gives points to a partner who is winning, and beats opponents
/// cheaply when the trick is worth it.</item>
/// <item><b>Difficult</b> also counts every card played (and, as dealer, the kitty), so it knows which of
/// its cards are now the highest left. It then plays its best options to the end on many random deals of the cards
/// it can't see (<see cref="TrExpert"/>), and keeps the one that works out best for its team.</item>
/// </list>
/// It never looks at other players' cards.
/// </summary>
public static class TrBot
{
    public static TrAction Decide(TrGame g, int seat, TrLevel level = TrLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        return g.Phase switch
        {
            TrPhase.Bidding => Bid(g, seat, level, rng),
            TrPhase.Burying => new TrAction(TrActionType.Bury, ChooseBury(g, seat, level)),
            TrPhase.Playing => new TrAction(TrActionType.Play, ChoosePlay(g, seat, level, rng)),
            _ => new TrAction(TrActionType.Ready),
        };
    }

    /// <summary>
    /// For the Hint button: first what the Difficult player would play (or bury), then other plays that are allowed,
    /// cheapest first. When following, those are the ones that would win the trick, and the lowest cards.
    /// </summary>
    public static List<IReadOnlyList<int>> Hints(TrGame g, int seat)
    {
        if (g.Phase == TrPhase.Burying) return [ChooseBury(g, seat, TrLevel.Difficult)];
        var hints = new List<IReadOnlyList<int>> { ChoosePlay(g, seat, TrLevel.Difficult, new Random(1)) };
        var t = g.Trump;
        if (g.CurrentTrick.Count > 0) hints.AddRange([.. WinningFollows(g, seat), LowestPlay(g, seat)]);
        else hints.AddRange(g.Hands[seat].GroupBy(t.Group).SelectMany(x => TrPlays.Shape(x.ToList(), t)!.Units).Select(u => u.Cards).OrderBy(c => c.Sum(x => Cost(x, t))));
        return hints.DistinctBy(h => string.Join(',', h.Select(TrCards.Face).Order())).ToList();
    }

    // ------------------------------------------------------------------ bidding

    static TrAction Bid(TrGame g, int seat, TrLevel level, Random rng)
    {
        var options = g.DeclareOptions(seat);
        if (options.Count == 0) return new TrAction(TrActionType.Pass);
        // Don't outbid a partner who already declared.
        if (g.Declaration is { } d && TrGame.TeamOf(d.Seat) == TrGame.TeamOf(seat) && d.Seat != seat) return new TrAction(TrActionType.Pass);
        var hand = g.Hands[seat];
        int TrumpCount(int suit) => hand.Count(c => TrCards.IsJoker(c) || TrCards.Value(c) == g.TrumpLevel || (suit >= 0 && TrCards.Suit(c) == suit));
        int threshold = level switch { TrLevel.Beginner => 6 + rng.Next(3), TrLevel.Medium => 8, _ => 8 };
        var best = options
            .Where(o => o.Suit >= 0)
            .Select(o => (o, n: TrumpCount(o.Suit) + (o.Strength == 2 ? 1 : 0)))
            .OrderByDescending(x => x.n).ThenBy(x => x.o.Strength)
            .FirstOrDefault();
        if (best.o is not null && best.n >= threshold + (g.Declaration is null ? 0 : 1))
        {
            // Use a single card unless a pair is needed to outbid.
            var single = options.FirstOrDefault(o => o.Suit == best.o.Suit && o.Strength == 1);
            return new TrAction(TrActionType.Declare, (single ?? best.o).Cards);
        }
        // No-trump with a pair of jokers only against an opponent's call, holding plenty of aces.
        if (g.Declaration is not null && hand.Count(c => TrCards.Value(c) == 14) >= 4 &&
            options.FirstOrDefault(o => o.Suit < 0) is { } nt)
            return new TrAction(TrActionType.Declare, nt.Cards);
        return new TrAction(TrActionType.Pass);
    }

    // ------------------------------------------------------------------ burying

    /// <summary>Eight cards to bury: from the shortest plain suits, low ones, keeping pairs, aces and (above Beginner) points.</summary>
    public static List<int> ChooseBury(TrGame g, int seat, TrLevel level)
    {
        var hand = g.Hands[seat];
        var t = g.Trump;
        var suitCounts = Enumerable.Range(0, 4).ToDictionary(s => s, s => hand.Count(c => t.Group(c) == s));
        var faceCounts = hand.GroupBy(TrCards.Face).ToDictionary(x => x.Key, x => x.Count());
        double Score(int c)
        {
            if (t.Group(c) == TrCards.TrumpGroup) return 1000 + t.Order(c);
            double s = t.Order(c);
            if (faceCounts[TrCards.Face(c)] == 2) s += 8;
            if (TrCards.Value(c) == 14) s += 15;
            if (level != TrLevel.Beginner)
            {
                s += TrCards.Points(c) * 2.2;
                s -= (6 - Math.Min(6, suitCounts[t.Group(c)])) * 2.5;   // short suits: bury them to make a void
            }
            return s;
        }
        return hand.OrderBy(Score).ThenBy(c => c).Take(TrGame.KittySize).ToList();
    }

    // ------------------------------------------------------------------ playing

    static double Cost(int card, TrTrump t) => (t.Group(card) == TrCards.TrumpGroup ? 20 : 0) + t.Order(card) + TrCards.Points(card) * 0.6;

    /// <summary>The cheapest legal play: lead the lowest single, or follow as low as the rules allow.</summary>
    public static List<int> LowestPlay(TrGame g, int seat)
    {
        var hand = g.Hands[seat];
        var t = g.Trump;
        if (g.CurrentTrick.Count == 0)
            return [hand.OrderBy(c => t.Group(c) == TrCards.TrumpGroup ? 1 : 0).ThenBy(c => TrCards.Points(c)).ThenBy(t.Order).First()];
        return Follow(hand, g.CurrentTrick[0].Cards, t, c => Cost(c, t));
    }

    /// <summary>
    /// A legal follow, choosing cards by <paramref name="cost"/> (cheapest first): all the led group's
    /// cards if that's all you have, then cheapest others; otherwise the tractor and pairs the rules ask
    /// for, then the cheapest singles.
    /// </summary>
    public static List<int> Follow(IReadOnlyList<int> hand, IReadOnlyList<int> led, TrTrump t, Func<int, double> cost)
    {
        int group = t.Group(led[0]);
        int n = led.Count;
        var inGroup = hand.Where(c => t.Group(c) == group).ToList();
        if (inGroup.Count <= n)
        {
            var rest = hand.Except(inGroup).OrderBy(cost).Take(n - inGroup.Count);
            return [.. inGroup, .. rest];
        }
        return Build(inGroup, TrPlays.Shape(led, t)!, n, t, cost);
    }

    /// <summary>Picks <paramref name="n"/> cards of one group in the led shape, as far as they allow it: the tractor and pairs, then the cheapest singles.</summary>
    static List<int> Build(IReadOnlyList<int> inGroup, TrShape ledShape, int n, TrTrump t, Func<int, double> cost)
    {
        var chosen = new List<int>();
        var pool = inGroup.ToList();
        int L = ledShape.LongestTractor;
        if (L >= 2)
        {
            var pairCards = pool.GroupBy(TrCards.Face).Where(x => x.Count() == 2).SelectMany(x => x).ToList();
            var tractors = pairCards.Count == 0 ? [] : TrPlays.Shape(pairCards, t)!.Units.Where(u => u.Kind == TrUnitKind.Tractor && u.Pairs >= L).ToList();
            if (tractors.Count > 0)
            {
                // Cheapest run of L pairs inside one of them.
                var options = new List<List<int>>();
                foreach (var tr in tractors)
                {
                    var pairs = tr.Cards.GroupBy(TrCards.Face).Select(x => x.ToList()).OrderBy(p => t.Order(p[0])).ToList();
                    for (int i = 0; i + L <= pairs.Count; i++) options.Add(pairs.Skip(i).Take(L).SelectMany(p => p).ToList());
                }
                var pick = options.MinBy(o => o.Sum(cost))!;
                chosen.AddRange(pick);
                foreach (var c in pick) pool.Remove(c);
            }
        }
        int needPairs = Math.Min(ledShape.Pairs, TrPlays.PairCount(inGroup)) - TrPlays.PairCount(chosen);
        var poolPairs = pool.GroupBy(TrCards.Face).Where(x => x.Count() == 2).Select(x => x.ToList()).OrderBy(p => p.Sum(cost)).ToList();
        foreach (var p in poolPairs)
        {
            if (needPairs <= 0 || chosen.Count + 2 > n) break;
            chosen.AddRange(p);
            foreach (var c in p) pool.Remove(c);
            needPairs--;
        }
        chosen.AddRange(pool.OrderBy(cost).Take(n - chosen.Count));
        return chosen;
    }

    /// <summary>The cards this seat hasn't seen: not in its hand, not played, and (for the dealer) not buried.</summary>
    static List<int> Unseen(TrGame g, int seat)
    {
        var seen = new HashSet<int>(g.Hands[seat].Concat(g.Played).Concat(g.CurrentTrick.SelectMany(p => p.Cards)));
        if (seat == g.Dealer) seen.UnionWith(g.Kitty);
        return Enumerable.Range(0, TrCards.Count).Where(c => !seen.Contains(c)).ToList();
    }

    static List<int> ChoosePlay(TrGame g, int seat, TrLevel level, Random rng)
    {
        var hand = g.Hands[seat];
        var t = g.Trump;
        if (level == TrLevel.Beginner)
        {
            if (g.CurrentTrick.Count > 0 && rng.NextDouble() < 0.3 && WinningFollows(g, seat).FirstOrDefault() is { } w) return w;
            return LowestPlay(g, seat);
        }
        var unseen = level == TrLevel.Difficult ? Unseen(g, seat) : null;
        var advised = g.CurrentTrick.Count == 0 ? Lead(g, seat, level, unseen, rng) : FollowSmart(g, seat, level, unseen);
        return level == TrLevel.Difficult ? [.. TrExpert.Choose(g, seat, Options(g, seat, advised, unseen!), rng)] : advised;
    }

    /// <summary>Most options the Difficult player's look-ahead compares.</summary>
    const int Shortlist = 14;

    /// <summary>What the Difficult player's look-ahead chooses between: what the rules of thumb advise first, then other sensible plays.</summary>
    internal static List<IReadOnlyList<int>> Options(TrGame g, int seat, IReadOnlyList<int> advised, List<int> unseen)
    {
        var hand = g.Hands[seat];
        var t = g.Trump;
        var options = new List<IReadOnlyList<int>> { advised };
        if (g.CurrentTrick.Count == 0)
        {
            foreach (var cards in hand.GroupBy(t.Group))
            {
                var units = TrPlays.Shape(cards.ToList(), t)!.Units;   // biggest first, then highest first
                var singles = units.Where(u => u.Kind == TrUnitKind.Single).ToList();
                options.AddRange(units.Where(u => u.Kind != TrUnitKind.Single).Take(2).Select(u => u.Cards));
                if (singles.Count > 0)
                {
                    options.Add(singles[0].Cards);
                    options.Add(singles[^1].Cards);
                    if (singles.FindLast(u => TrCards.Points(u.Cards) == 0) is { } plain) options.Add(plain.Cards);
                }
                var sure = units.Where(u => !TrPlays.CanBeat(unseen, u, cards.Key, t)).ToList();
                if (sure.Count > 1) options.Add(sure.SelectMany(u => u.Cards).ToList());
                if (sure.Count > 0) options.Add(sure[0].Cards);
            }
        }
        else
        {
            var led = g.CurrentTrick[0].Cards;
            options.Add(Follow(hand, led, t, c => Cost(c, t) + TrCards.Points(c) * 2));      // low, keeping points
            options.Add(Follow(hand, led, t, c => Cost(c, t) * 0.2 - TrCards.Points(c) * 3 + (t.IsTrump(c) ? 15 : 0)));   // giving points
            var wins = WinningFollows(g, seat);
            if (wins.Count > 0) options.AddRange([wins[0], wins[^1], wins[wins.Count / 2]]);
            if (wins.Find(w => TrCards.Points(w) > 0) is { } scoring) options.Add(scoring);
            // Out of the suit: get rid of the last cards of another one.
            if (hand.Count(c => t.Group(c) == t.Group(led[0])) < led.Count)
                foreach (int group in hand.Select(t.Group).Where(x => x != TrCards.TrumpGroup).Distinct())
                    options.Add(Follow(hand, led, t, c => Cost(c, t) + TrCards.Points(c) * 2 - (t.Group(c) == group ? 60 : 0)));
        }
        return options.DistinctBy(o => string.Join(',', o.Select(TrCards.Face).Order())).Take(Shortlist).ToList();
    }

    /// <summary>Is this unit sure to win: nobody can hold anything higher of the same kind?</summary>
    static bool IsSure(TrUnit u, int group, TrTrump t, List<int>? unseen, IReadOnlyList<int> hand, TrGame g)
    {
        if (unseen is not null) return !TrPlays.CanBeat(unseen, u, group, t);
        // Medium: by rank alone. An ace in a plain suit, or the top pair, counts as sure; trumps only at the very top.
        int top = group == TrCards.TrumpGroup ? (t.NoTrump ? 2 : 15) : 11;
        return u.TopOrder >= top;
    }

    static List<int> Lead(TrGame g, int seat, TrLevel level, List<int>? unseen, Random rng)
    {
        var hand = g.Hands[seat];
        var t = g.Trump;
        bool declarer = TrGame.TeamOf(seat) == g.DeclarerTeam;
        var groups = hand.GroupBy(t.Group).ToDictionary(x => x.Key, x => x.ToList());
        var units = new List<(TrUnit U, int Group)>();
        foreach (var (group, cards) in groups)
            foreach (var u in TrPlays.Shape(cards, t)!.Units) units.Add((u, group));

        // 1. Sure winners in plain suits, biggest units first (they also safely carry points).
        var sure = units.Where(x => x.Group != TrCards.TrumpGroup && IsSure(x.U, x.Group, t, unseen, hand, g))
            .OrderByDescending(x => x.U.Size).ThenByDescending(x => TrCards.Points(x.U.Cards)).ToList();
        if (sure.Count > 0)
        {
            // Throw every sure unit of that suit together when nobody could beat any of them (Difficult knows).
            var first = sure[0];
            if (level == TrLevel.Difficult)
            {
                var all = sure.Where(x => x.Group == first.Group).SelectMany(x => x.U.Cards).ToList();
                if (all.Count > first.U.Size) return all;
            }
            return first.U.Cards.ToList();
        }

        // 2. Declarers strong in trumps draw them with pairs/tractors or top trumps.
        int myTrumps = groups.TryGetValue(TrCards.TrumpGroup, out var tr) ? tr.Count : 0;
        int trumpsOut = unseen?.Count(t.IsTrump) ?? Math.Max(0, 36 - myTrumps - g.Played.Count(t.IsTrump));
        if (declarer && myTrumps >= 8 && myTrumps > trumpsOut / 2)
        {
            var trumpUnit = units.Where(x => x.Group == TrCards.TrumpGroup)
                .OrderByDescending(x => x.U.Kind == TrUnitKind.Single ? 0 : x.U.Size).ThenByDescending(x => x.U.TopOrder).First();
            if (trumpUnit.U.Kind != TrUnitKind.Single || IsSure(trumpUnit.U, TrCards.TrumpGroup, t, unseen, hand, g))
                return trumpUnit.U.Cards.ToList();
        }

        // 3. Pairs and tractors in plain suits without points are good leads (others must break pairs to follow).
        var plainPair = units.Where(x => x.Group != TrCards.TrumpGroup && x.U.Kind != TrUnitKind.Single && TrCards.Points(x.U.Cards) == 0)
            .OrderByDescending(x => x.U.Size).ThenByDescending(x => x.U.TopOrder).FirstOrDefault();
        if (plainPair.U is not null && plainPair.U.TopOrder >= 7) return plainPair.U.Cards.ToList();

        // 4. A low single from the shortest plain suit (to make a void), avoiding points.
        var plainSingles = units.Where(x => x.Group != TrCards.TrumpGroup && x.U.Kind == TrUnitKind.Single).ToList();
        if (plainSingles.Count > 0)
        {
            var pick = plainSingles
                .OrderBy(x => TrCards.Points(x.U.Cards) > 0 ? 1 : 0)
                .ThenBy(x => groups[x.Group].Count)
                .ThenBy(x => x.U.TopOrder).First();
            return pick.U.Cards.ToList();
        }
        // 5. Whatever is cheapest.
        return units.OrderBy(x => x.U.Cards.Sum(c => Cost(c, t))).First().U.Cards.ToList();
    }

    /// <summary>Legal plays that would beat the trick so far, cheapest first.</summary>
    static List<List<int>> WinningFollows(TrGame g, int seat)
    {
        var hand = g.Hands[seat];
        var t = g.Trump;
        var led = g.CurrentTrick[0].Cards;
        var best = g.CurrentTrick.First(p => p.Seat == g.TrickLeader()).Cards;
        var ledShape = TrPlays.Shape(led, t)!;
        int group = t.Group(led[0]);
        var inGroup = hand.Where(c => t.Group(c) == group).ToList();
        var candidates = new List<List<int>>();
        // Same group (or trumps when void in a plain suit): build the led shape from the highest-order choices.
        var searchGroups = new List<int> { group };
        if (inGroup.Count == 0 && group != TrCards.TrumpGroup) searchGroups.Add(TrCards.TrumpGroup);
        foreach (var sg in searchGroups)
        {
            var cards = hand.Where(c => t.Group(c) == sg).ToList();
            if (cards.Count < led.Count) continue;
            if (!ledShape.IsSingleUnit)
            {
                // A throw: only trumps can win it, with the cheapest or (over someone else's trumps) the highest that fit.
                if (sg != TrCards.TrumpGroup) continue;
                candidates.Add(Build(cards, ledShape, led.Count, t, c => Cost(c, t)));
                candidates.Add(Build(cards, ledShape, led.Count, t, c => -t.Order(c)));
            }
            else
            {
                var unit = ledShape.Units[0];
                if (unit.Kind == TrUnitKind.Single)
                    candidates.AddRange(cards.Select(c => new List<int> { c }));
                else
                {
                    var pairs = cards.GroupBy(TrCards.Face).Where(x => x.Count() == 2).Select(x => x.ToList()).OrderBy(p => t.Order(p[0])).ToList();
                    if (unit.Kind == TrUnitKind.Pair) candidates.AddRange(pairs);
                    else if (pairs.Count >= unit.Pairs)
                    {
                        var shape = TrPlays.Shape(pairs.SelectMany(p => p).ToList(), t)!;
                        foreach (var tu in shape.Units.Where(u => u.Kind == TrUnitKind.Tractor && u.Pairs >= unit.Pairs))
                        {
                            var tp = tu.Cards.GroupBy(TrCards.Face).Select(x => x.ToList()).OrderBy(p => t.Order(p[0])).ToList();
                            for (int i = 0; i + unit.Pairs <= tp.Count; i++) candidates.Add(tp.Skip(i).Take(unit.Pairs).SelectMany(p => p).ToList());
                        }
                    }
                }
            }
        }
        return candidates
            .Where(c => g.CheckPlay(seat, c) && TrPlays.Beats(c, best, led, t))
            .OrderBy(c => c.Sum(x => Cost(x, t)))
            .ToList();
    }

    static List<int> FollowSmart(TrGame g, int seat, TrLevel level, List<int>? unseen)
    {
        var hand = g.Hands[seat];
        var t = g.Trump;
        var trick = g.CurrentTrick;
        int leader = g.TrickLeader();
        bool partnerWinning = TrGame.TeamOf(leader) == TrGame.TeamOf(seat);
        bool last = trick.Count == TrGame.Players - 1;
        int trickPoints = trick.Sum(p => TrCards.Points(p.Cards));
        var led = trick[0].Cards;
        int group = t.Group(led[0]);

        // Is the partner's play likely to hold? Last to play, or (Difficult) nobody can beat it.
        bool partnerSafe = partnerWinning && (last || (unseen is not null && level == TrLevel.Difficult &&
            TrPlays.Shape(trick.First(p => p.Seat == leader).Cards, t) is { IsSingleUnit: true } s &&
            !TrPlays.CanBeat(unseen, s.Units[0], t.Group(trick.First(p => p.Seat == leader).Cards[0]), t)));

        if (partnerWinning)
        {
            // Feed points to a partner who will win; otherwise play low.
            Func<int, double> cost = partnerSafe || last
                ? c => -TrCards.Points(c) * 3 + Cost(c, t) * 0.2 + (t.Group(c) == TrCards.TrumpGroup && group != TrCards.TrumpGroup ? 15 : 0)
                : c => Cost(c, t);
            return Follow(hand, led, t, cost);
        }

        var wins = WinningFollows(g, seat);
        if (wins.Count > 0)
        {
            var cheapest = wins[0];
            double price = cheapest.Sum(c => Cost(c, t));
            bool worth = trickPoints >= 10 || last || price < 25 || (TrGame.TeamOf(seat) != g.DeclarerTeam && trickPoints > 0);
            // A winning play when last should also carry points if it can.
            if (worth) return cheapest;
        }
        // Can't (or won't) win: play low and keep points away from the opponents.
        return Follow(hand, led, t, c => Cost(c, t) + TrCards.Points(c) * 2);
    }
}
