namespace GameWeb.Games.DouDizhu;

public enum DdzLevel { Beginner, Medium, Difficult }

/// <summary>
/// Rule-based computer players at three levels.
/// <list type="bullet">
/// <item><b>Beginner</b> bids too boldly, leads its lowest single or pair, beats whatever it can (bombs
/// included) and sometimes passes for no reason. It doesn't help its partner much.</item>
/// <item><b>Medium</b> bids by hand strength, leads its cheapest useful play, follows with the lowest play
/// that wins, keeps bombs for when an opponent is close to going out. As a farmer it works with its partner: it never
/// takes a trick the partner has won, covers their low cards before the landlord plays, and leads low
/// to a partner who is nearly out.</item>
/// <item><b>Difficult</b> plans its whole hand: it counts how many plays it needs to go out, and picks the
/// lead or answer that keeps that number lowest. It tracks the cards still out, so it knows which of its
/// plays can't be beaten and uses them to keep the lead on the way out. It feeds a partner who is about
/// to go out, and stops an opponent with one or two cards left.</item>
/// </list>
/// </summary>
public static class DdzBot
{
    public static DdzAction Decide(DdzGame g, int seat, DdzLevel level = DdzLevel.Medium, Random? rng = null)
    {
        rng ??= Random.Shared;
        return (g.Phase, level) switch
        {
            (DdzPhase.Bidding, DdzLevel.Beginner) => BeginnerBid(g, seat, rng),
            (DdzPhase.Bidding, DdzLevel.Difficult) => DdzExpert.Bid(g, seat),
            (DdzPhase.Bidding, _) => DecideBid(g, seat),
            (DdzPhase.Doubling, DdzLevel.Difficult) => DoubleIf(
                // Farmers wait for more: the landlord plays better than the Medium play they imagine.
                DdzExpert.WinChance(g, seat, rng) >= (seat == g.Landlord ? 0.55 : 0.7)),
            (DdzPhase.Doubling, _) => DecideDouble(g, seat, level == DdzLevel.Beginner ? rng.Next(-1, 5) : 0),
            (DdzPhase.Playing, DdzLevel.Beginner) => BeginnerPlay(g, seat, rng),
            (DdzPhase.Playing, DdzLevel.Difficult) => DdzExpert.Play(g, seat, rng),
            (DdzPhase.Playing, _) => DecidePlay(g, seat),
            _ => new DdzAction(DdzActionType.Ready),
        };
    }

    /// <summary>A rough measure of how good a hand is for being the landlord.</summary>
    public static int Strength(IReadOnlyList<int> hand)
    {
        var c = Cards.RankCounts(hand);
        int s = 0;
        if (c[Cards.RankBigJoker] > 0) s += 4;
        if (c[Cards.RankSmallJoker] > 0) s += 3;
        if (c[Cards.RankBigJoker] > 0 && c[Cards.RankSmallJoker] > 0) s += 2;   // the rocket
        s += 2 * c[Cards.RankTwo];
        s += c[Cards.RankAce];
        for (int r = 0; r <= Cards.RankTwo; r++) if (c[r] == 4) s += 5;
        // Many lone low cards are hard to get rid of.
        int loneLow = Enumerable.Range(0, 8).Count(r => c[r] == 1);
        s -= Math.Max(0, loneLow - 3);
        return s;
    }

    /// <summary>
    /// Bids by <see cref="Strength"/>: 1 point from 6, 2 from 8, 3 from 11. With robbing: calls from 6, and robs from
    /// 9, where a landlord wins more than half the time.
    /// </summary>
    internal static DdzAction BidFor(DdzGame g, int strength) =>
        g.Settings.Robbing
            ? strength >= (g.Bid == 0 ? 6 : 9) ? new DdzAction(DdzActionType.Bid, 1) : new DdzAction(DdzActionType.Pass)
            : BidUpTo(g, strength >= 11 ? 3 : strength >= 8 ? 2 : strength >= 6 ? 1 : 0);

    static DdzAction DoubleIf(bool yes) => new(yes ? DdzActionType.Double : DdzActionType.Pass);

    /// <summary>Doubles with a hand that wins about 58 times in 100 (measured): a landlord needs more, with 20 cards to play.</summary>
    static DdzAction DecideDouble(DdzGame g, int seat, int optimism) =>
        DoubleIf(Strength(g.Hands[seat]) + optimism >= (seat == g.Landlord ? 14 : 9));

    static DdzAction BidUpTo(DdzGame g, int want) =>
        want > g.Bid ? new DdzAction(DdzActionType.Bid, want) : new DdzAction(DdzActionType.Pass);

    static DdzAction DecideBid(DdzGame g, int seat) => BidFor(g, Strength(g.Hands[seat]));

    // ---------- Beginner ----------

    static DdzAction BeginnerBid(DdzGame g, int seat, Random rng)
    {
        int s = Strength(g.Hands[seat]) + rng.Next(-1, 3);   // optimistic, and a bit random
        if (g.Settings.Robbing) return BidFor(g, s + 2);
        return BidUpTo(g, s >= 9 ? 3 : s >= 6 ? 2 : s >= 4 ? 1 : 0);
    }

    static DdzAction BeginnerPlay(DdzGame g, int seat, Random rng)
    {
        var hand = g.Hands[seat];
        DdzCombo? choice;
        if (g.LastCombo is null)
        {
            choice = Combos.Analyze(hand).FirstOrDefault();
            if (choice is null)
            {
                // Its lowest single or pair; now and then a longer play it happens to notice.
                var options = Combos.LeadOptions(hand);
                bool simple = rng.NextDouble() < 0.6;
                choice = options
                    .Where(o => !simple || o.Kind is DdzKind.Single or DdzKind.Pair)
                    .OrderBy(o => o.Rank - (o.Length - 1)).ThenBy(o => o.Cards.Count)
                    .FirstOrDefault() ?? options[0];
            }
        }
        else
        {
            var candidates = Combos.Beating(hand, g.LastCombo);
            choice = candidates.FirstOrDefault(c => c.Cards.Count == hand.Count) ?? candidates.FirstOrDefault();
            bool partnerWinning = g.SameSide(g.LastSeat, seat) && g.LastSeat != seat;
            if (choice is not null && choice.Cards.Count != hand.Count
                && (rng.NextDouble() < 0.2 || (partnerWinning && rng.NextDouble() < 0.5)))
                choice = null;
        }
        return choice is null ? new DdzAction(DdzActionType.Pass) : new DdzAction(DdzActionType.Play, Cards: choice.Cards);
    }

    // ---------- Medium ----------

    static DdzAction DecidePlay(DdzGame g, int seat)
    {
        var hand = g.Hands[seat];
        var choice = g.LastCombo is null ? ChooseLead(g, seat, hand) : ChooseFollow(g, seat, hand, g.LastCombo);
        return choice is null ? new DdzAction(DdzActionType.Pass) : new DdzAction(DdzActionType.Play, Cards: choice.Cards);
    }

    /// <summary>Opponents' smallest hand: how close the other side is to going out.</summary>
    internal static int DangerCards(DdzGame g, int seat) =>
        Enumerable.Range(0, DdzGame.Players).Where(s => !g.SameSide(s, seat)).Min(s => g.Hands[s].Count);

    static DdzCombo ChooseLead(DdzGame g, int seat, List<int> hand)
    {
        // Everything in one go?
        if (Combos.Analyze(hand).FirstOrDefault() is { } all) return all;

        var bombRanks = BombRanks(hand);
        var options = Combos.LeadOptions(hand)
            .Where(o => !o.Cards.Any(c => bombRanks.Contains(Cards.Rank(c))))   // don't break bombs
            .ToList();
        if (options.Count == 0) options = Combos.LeadOptions(hand);
        if (options.Count == 0) return Combos.OfKind(hand, DdzKind.Single, 1, -1).First();

        // A farmer whose partner plays next and is about to go out: lead something low they can finish on.
        if (PartnerNext(g, seat))
        {
            int left = g.Hands[Next(seat)].Count;
            if (left == 2 && Combos.OfKind(hand, DdzKind.Pair, 1, -1).FirstOrDefault() is { } pair && pair.Rank < Cards.RankAce) return pair;
            if (left <= 2) return Combos.OfKind(hand, DdzKind.Single, 1, -1).First();
        }

        int danger = DangerCards(g, seat);
        DdzCombo best = options.OrderBy(o => LeadCost(o, danger)).First();
        // An opponent with one card left: don't hand them an easy single; lead high if a single it must be.
        if (best.Kind == DdzKind.Single && danger == 1)
        {
            var other = options.FirstOrDefault(o => o.Kind != DdzKind.Single);
            best = other ?? Combos.OfKind(hand, DdzKind.Single, 1, -1).Last();
        }
        return best;
    }

    /// <summary>Lower is better: start low, and get rid of many cards at once.</summary>
    static double LeadCost(DdzCombo o, int danger)
    {
        int low = o.Rank - (o.Length - 1);
        double cost = low * 2 - o.Cards.Count;
        if (o.Rank >= Cards.RankTwo) cost += 20;              // keep 2s and jokers for control
        if (danger <= 2 && o.Cards.Count <= danger) cost += 15; // don't lead what they can match and finish with
        return cost;
    }

    static DdzCombo? ChooseFollow(DdzGame g, int seat, List<int> hand, DdzCombo lead)
    {
        var candidates = Combos.Beating(hand, lead);
        if (candidates.Count == 0) return null;

        // Going out with this play wins the hand: always do it.
        var finishing = candidates.FirstOrDefault(c => c.Cards.Count == hand.Count);
        if (finishing is not null) return finishing;

        if (seat != g.Landlord) return FarmerFollow(g, seat, hand, lead, candidates);
        int danger = DangerCards(g, seat);
        var bombRanks = BombRanks(hand);
        var normal = candidates.Where(c => !c.IsBomb && !c.Cards.Any(x => bombRanks.Contains(Cards.Rank(x)))).ToList();
        if (normal.Count > 0)
        {
            var pick = normal[0];   // the lowest that wins
            // Don't spend 2s or jokers on a low single or pair early on, unless the other side is close to out.
            if (pick.Rank >= Cards.RankTwo && lead.Rank < 8 && danger > 5 && hand.Count > 6) return null;
            return pick;
        }

        // Only bombs left: use one when the other side is close to winning, or when we're nearly out.
        var bomb = candidates.FirstOrDefault(c => c.IsBomb);
        if (bomb is not null && (danger <= 5 || hand.Count - bomb.Cards.Count <= 4)) return bomb;
        return null;
    }

    static int Next(int seat) => (seat + 1) % DdzGame.Players;

    /// <summary>A farmer who plays just before the other farmer (so the landlord has just played, or passed).</summary>
    static bool PartnerNext(DdzGame g, int seat) => seat != g.Landlord && Next(seat) != g.Landlord;

    /// <summary>
    /// The two farmers share the work. Neither takes a trick the other has won. The one who plays before the
    /// landlord covers the partner's low cards, so the landlord can't get rid of small ones cheaply, and is the
    /// last chance to stop the landlord's own play. The other can leave a low play to their partner.
    /// </summary>
    static DdzCombo? FarmerFollow(DdzGame g, int seat, List<int> hand, DdzCombo lead, List<DdzCombo> candidates)
    {
        int danger = g.Hands[g.Landlord].Count;
        bool partnerNext = PartnerNext(g, seat);
        var counts = Cards.RankCounts(hand);
        var bombRanks = BombRanks(hand);
        var normal = candidates.Where(c => !c.IsBomb && !c.Cards.Any(x => bombRanks.Contains(Cards.Rank(x)))).ToList();
        bool simple = lead.Kind is DdzKind.Single or DdzKind.Pair;
        // Does the play split a pair, three of a kind or straight?
        bool Splits(DdzCombo c) => simple && (counts[c.Rank] != c.Cards.Count || (c.Cards.Count == 1 && InStraight(counts, c.Rank)));

        if (g.LastSeat != g.Landlord)
        {
            // The partner's play stands. If the landlord has already passed on it, the trick is won.
            if (partnerNext || !simple) return null;
            if (danger <= 2 && lead.Cards.Count <= danger && lead.Rank < Cards.RankAce) return normal.LastOrDefault();
            return lead.Rank < CoverBelow
                ? normal.FirstOrDefault(c => c.Rank >= CoverBelow && c.Rank <= Cards.RankAce && !Splits(c))
                : null;
        }

        if (normal.Count > 0)
        {
            // The landlord is about to go out: play high, so that their last cards don't win.
            if (simple && danger <= 2) return partnerNext && danger > lead.Cards.Count ? normal[0] : normal[^1];
            var pick = normal.FirstOrDefault(c => !Splits(c)) ?? normal[0];
            bool canLeave = partnerNext && lead.Rank < CoverBelow && danger > 5;
            if (canLeave && (Splits(pick) || pick.Rank >= Cards.RankTwo)) return null;
            if (pick.Rank >= Cards.RankTwo && lead.Rank < CoverBelow && danger > 8 && hand.Count > 6) return null;
            return pick;
        }

        var bomb = candidates.FirstOrDefault(c => c.IsBomb);
        return bomb is not null && (danger <= 5 || hand.Count - bomb.Cards.Count <= 4) ? bomb : null;
    }

    /// <summary>Jack: plays below this are low enough to cover for a partner, or to leave to one.</summary>
    const int CoverBelow = 8;

    /// <summary>Is this lone card part of a run of five or more?</summary>
    static bool InStraight(int[] counts, int rank)
    {
        if (rank > Combos.SequenceTop) return false;
        int low = rank, high = rank;
        while (low > 0 && counts[low - 1] > 0) low--;
        while (high < Combos.SequenceTop && counts[high + 1] > 0) high++;
        return high - low >= 4;
    }

    internal static HashSet<int> BombRanks(IReadOnlyList<int> hand)
    {
        var c = Cards.RankCounts(hand);
        var set = Enumerable.Range(0, Cards.RankCount).Where(r => c[r] == 4).ToHashSet();
        if (c[Cards.RankSmallJoker] == 1 && c[Cards.RankBigJoker] == 1)
        {
            set.Add(Cards.RankSmallJoker);
            set.Add(Cards.RankBigJoker);
        }
        return set;
    }
}
