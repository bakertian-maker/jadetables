using System.Numerics;

namespace GameWeb.Games.RunFast;

/// <summary>
/// The Difficult player's look-ahead. It deals the cards it can't see at random between the other two players many
/// times, tries each of its best few plays on every one of those deals, plays each to the end, and keeps the play that
/// scores best on average: cards left, springs and bombs all count. It only knows what a player at the table knows.
///
/// Suits never matter here, so a hand is one number: how many cards of each rank, four bits a rank with the 3s lowest.
/// </summary>
static class RfExpert
{
    /// <summary>Random deals tried for each option.</summary>
    const int Samples = 120;

    /// <summary>How clearly (in standard errors) another option has to beat the first one to replace it.</summary>
    const double Doubt = 1.5;

    /// <summary>
    /// The best of <paramref name="options"/>. The first is what the rules advise, and it stays unless another is
    /// better by more than luck of the deals would explain.
    /// </summary>
    public static RfCombo Choose(RfGame g, int seat, IReadOnlyList<RfCombo> options, Random rng)
    {
        if (options.Count == 1) return options[0];
        var known = g.Hands[seat].Concat(g.Played).ToHashSet();
        var hidden = RfCards.Pack.Where(c => !known.Contains(c)).Select(RfCards.Rank).ToArray();
        int next = RfGame.NextSeat(seat), after = RfGame.NextSeat(next);
        var playout = new Playout(g, seat);
        var first = options.Select(o => (HandOf(o.Cards), Play.Of(o))).ToArray();
        var hands = new ulong[RfGame.Players];
        hands[seat] = HandOf(g.Hands[seat]);
        var gain = new double[options.Count];      // compared with the first option, on the same deals
        var squares = new double[options.Count];
        for (int k = 0; k < Samples; k++)
        {
            rng.Shuffle(hidden);
            hands[next] = hands[after] = 0;
            for (int i = 0; i < hidden.Length; i++) hands[i < g.Hands[next].Count ? next : after] += One(hidden[i]);
            double advised = 0;
            for (int i = 0; i < first.Length; i++)
            {
                double score = playout.Run(first[i].Item1, first[i].Item2, hands);
                if (i == 0) advised = score;
                gain[i] += score - advised;
                squares[i] += (score - advised) * (score - advised);
            }
        }
        int best = 0;
        double bestGain = 0;
        for (int i = 1; i < options.Count; i++)
        {
            double spread = Math.Sqrt(Math.Max(0, squares[i] - gain[i] * gain[i] / Samples));
            double sure = gain[i] - Doubt * spread;
            if (sure > bestGain + 1e-9) (best, bestGain) = (i, sure);
        }
        return options[best];
    }

    const int Ranks = RfCards.RankTwo + 1;

    static ulong One(int rank) => 1UL << (rank * 4);
    internal static int Held(ulong hand, int rank) => (int)(hand >> (rank * 4) & 15);
    static int Lowest(ulong hand) => BitOperations.TrailingZeroCount(hand) / 4;
    static int Highest(ulong hand) => (63 - BitOperations.LeadingZeroCount(hand)) / 4;

    internal static ulong HandOf(IEnumerable<int> cards)
    {
        ulong hand = 0;
        foreach (int c in cards) hand += One(RfCards.Rank(c));
        return hand;
    }

    internal static int Size(ulong hand)
    {
        int n = 0;
        for (; hand != 0; hand >>= 4) n += (int)(hand & 15);
        return n;
    }

    /// <summary>What decides whether one play beats another, as in <see cref="RfCombo"/>.</summary>
    internal readonly record struct Play(RfKind Kind, int Key, int Length)
    {
        public static Play Of(RfCombo p) => new(p.Kind, p.Key, p.Length);
    }

    /// <summary><see cref="One"/> card of each of <paramref name="length"/> ranks from <paramref name="low"/> up.</summary>
    static ulong Run(int low, int length) => (0x1111111111111UL >> ((13 - length) * 4)) << (low * 4);

    /// <summary>Does the hand hold at least <paramref name="each"/> cards of every rank in the run?</summary>
    static bool Holds(ulong hand, int low, int length, int each)
    {
        for (int r = low; r < low + length; r++) if (Held(hand, r) < each) return false;
        return true;
    }

    static double SingleControl(int rank) => rank switch { RfCards.RankTwo => 0.9, RfCards.RankAce => 0.5, 10 => 0.25, 9 => 0.1, _ => 0 };
    static double PairControl(int rank) => rank switch { RfCards.RankAce => 0.65, 10 => 0.35, 9 => 0.15, _ => 0 };
    static double RunControl(int each, int top, int length) => each switch
    {
        1 => Math.Min(0.95, 0.15 + 0.07 * (length - 5) + 0.25 * top / 11.0),
        2 => Math.Min(0.9, 0.15 + 0.1 * (length - 2) + 0.25 * top / 11.0),
        _ => 0.7,
    };

    /// <summary>
    /// The cheapest answer to <paramref name="last"/>, or 0 cards when nothing in the hand beats it. The rules make a
    /// player answer if they can, so this finds one whenever there is one.
    /// </summary>
    /// <param name="highestOnly">The next player has one card: a single must be the highest.</param>
    internal static (ulong Cards, Play Play) Answer(ulong hand, Play last, bool highestOnly)
    {
        int size = Size(hand);
        switch (last.Kind)
        {
            case RfKind.Single:
                if (highestOnly)
                {
                    int top = Highest(hand);
                    if (top > last.Key) return (One(top), new(RfKind.Single, top, 1));
                    break;
                }
                goto case RfKind.Pair;
            case RfKind.Pair:
            {
                int need = last.Kind == RfKind.Single ? 1 : 2, pick = -1;
                double best = double.MaxValue;
                for (int r = last.Key + 1; r < Ranks; r++)
                {
                    int held = Held(hand, r);
                    if (held < need) continue;
                    double cost = 0.05 * r + (held == 4 ? 3 : held > need ? 0.4 : 0) + (r >= RfCards.RankAce ? 0.2 : 0);
                    // Out of a straight?
                    if (held == need && need == 1 && r < RfCards.RankTwo)
                        for (int low = Math.Max(0, r - 4); low <= Math.Min(r, RfCards.RankAce - 4); low++)
                            if (Holds(hand, low, 5, 1)) { cost += 0.6; break; }
                    if (cost < best) (best, pick) = (cost, r);
                }
                if (pick >= 0) return ((ulong)need << (pick * 4), new(last.Kind, pick, 1));
                break;
            }
            case RfKind.Straight or RfKind.PairRun:
            {
                int each = last.Kind == RfKind.Straight ? 1 : 2;
                for (int top = last.Key + 1; top <= RfCards.RankAce; top++)
                    if (Holds(hand, top - last.Length + 1, last.Length, each))
                        return ((ulong)each * Run(top - last.Length + 1, last.Length), new(last.Kind, top, last.Length));
                break;
            }
            case RfKind.TripleWithTwo or RfKind.Plane:
                for (int top = last.Key + 1; top <= RfCards.RankAce; top++)
                {
                    if (!Holds(hand, top - last.Length + 1, last.Length, 3)) continue;
                    ulong threes = 3 * Run(top - last.Length + 1, last.Length);
                    if (Kickers(hand, threes, size) is not { } kickers) continue;
                    return (threes + kickers, new(last.Kind, top, last.Length));
                }
                break;
        }
        for (int r = last.Kind == RfKind.Bomb ? last.Key + 1 : 0; r < Ranks; r++)
            if (Held(hand, r) == 4) return (4 * One(r), new(RfKind.Bomb, r, 1));
        return default;
    }

    /// <summary>The cards that threes take along, two each: low singles first, then low pairs. Fewer only when they are the last cards; null when there aren't enough.</summary>
    static ulong? Kickers(ulong hand, ulong threes, int size)
    {
        int count = Size(threes) / 3, need = 2 * count;
        ulong spare = 0;
        for (int r = 0; r < Ranks; r++) if (Held(threes, r) == 0) spare |= hand & (15UL << (r * 4));
        int have = Size(spare);
        if (have <= need) return have == need || have + 3 * count == size ? spare : null;
        ulong taken = 0;
        for (int most = 1; most <= 4 && need > 0; most++)
            for (int r = 0; r < Ranks && need > 0; r++)
            {
                if (Held(spare, r) != most || most == 1 && r >= RfCards.RankAce && need < have - 1) continue;
                int n = Math.Min(most, need);
                taken += (ulong)n << (r * 4);
                need -= n;
            }
        // What is left out above: high singles.
        for (int r = 0; r < Ranks && need > 0; r++)
            for (int left = Held(spare - taken, r); left > 0 && need > 0; left--, need--) taken += One(r);
        return taken;
    }

    /// <summary>A run a hand could be split into: a straight, pairs or threes in a row.</summary>
    readonly record struct Sequence(int Low, int Length, int Each)
    {
        public int Top => Low + Length - 1;
        public ulong Cards => (ulong)Each * Run(Low, Length);
        public double Cost => 1 - RunControl(Each, Top, Length);
    }

    /// <summary>Chooses leads: splits the hand into as few plays as it can, then picks which to lead.</summary>
    internal sealed class Leader
    {
        readonly Sequence[] _runs = new Sequence[80];
        readonly Sequence[] _plan = new Sequence[2];

        /// <param name="next">Cards the next player holds.</param>
        /// <param name="low">The fewest cards another player holds.</param>
        public (ulong Cards, Play Play) Lead(ulong hand, int size, int next, int low)
        {
            int planned = Split(hand);
            ulong rest = hand;
            for (int i = 0; i < planned; i++) rest -= _plan[i].Cards;

            // How many of the plays probably don't win their trick.
            int weak = 0, plays = planned, slots = 0;
            for (int i = 0; i < planned; i++)
            {
                if (_plan[i].Each == 3) slots += 2 * _plan[i].Length;
                else if (_plan[i].Cost > 0.4) weak++;
            }
            for (int r = 0; r < Ranks; r++) if (Held(rest, r) == 3) { slots += 2; plays++; }
            for (int r = 0; r < Ranks; r++)
            {
                int held = Held(rest, r);
                if (held is 1 or 2)
                {
                    if (slots >= held) { slots -= held; continue; }
                    plays++;
                    if ((held == 1 ? SingleControl(r) : PairControl(r)) < 0.6) weak++;
                }
                else if (held == 4) plays++;
            }

            double early = Math.Clamp((low - 3) / 8.0, 0, 1), best = double.MaxValue;
            (ulong Cards, Play Play) pick = default;
            void Consider(ulong cards, Play play, double control, int count)
            {
                double cost = control * (0.4 + 0.6 * early) + 0.01 * play.Key - 0.06 * count + (play.Kind == RfKind.Bomb ? 0.5 * early : 0);
                // One weak play left: win with the strong ones first, and go out on it.
                if (weak <= 1 && plays > 1 && control < 0.6) cost += 3;
                // Don't lead what someone could go out on.
                if (count <= 2 && count <= low && low <= 2) cost += 1 - 0.05 * play.Key;
                if (count == size) cost = -10;
                if (cost < best) (best, pick) = (cost, (cards, play));
            }
            void WithKickers(ulong threes, Play play, double control)
            {
                if (Kickers(hand, threes, size) is { } kickers) Consider(threes + kickers, play, control, Size(threes + kickers));
            }

            for (int i = 0; i < planned; i++)
            {
                var run = _plan[i];
                if (run.Each == 3) WithKickers(run.Cards, new(RfKind.Plane, run.Top, run.Length), 1 - run.Cost);
                else Consider(run.Cards, new(run.Each == 1 ? RfKind.Straight : RfKind.PairRun, run.Top, run.Length), 1 - run.Cost, run.Each * run.Length);
            }
            int highest = Highest(hand);
            for (int r = 0; r < Ranks; r++)
            {
                int held = Held(rest, r);
                if (held == 4) Consider(4 * One(r), new(RfKind.Bomb, r, 1), 1, 4);
                else if (held == 3) WithKickers(3 * One(r), new(RfKind.TripleWithTwo, r, 1), 0.2 + 0.05 * r);
                else if (held == 2) Consider(2 * One(r), new(RfKind.Pair, r, 1), PairControl(r), 2);
                else if (held == 1 && (next > 1 || r == highest)) Consider(One(r), new(RfKind.Single, r, 1), SingleControl(r), 1);
            }
            // Only a single that isn't allowed, or threes without enough to carry: the highest card is always allowed.
            return pick.Cards != 0 ? pick : (One(highest), new(RfKind.Single, highest, 1));
        }

        /// <summary>Finds the best one or two runs to take out; gives how many.</summary>
        int Split(ulong hand)
        {
            int count = 0, planned = 0;
            for (int each = 1; each <= 3; each++)
                for (int low = 0, least = each == 1 ? 5 : 2; low + least - 1 <= RfCards.RankAce; low++)
                    for (int high = low; high <= RfCards.RankAce && Held(hand, high) is < 4 and var n && n >= each; high++)
                        if (high - low + 1 >= least) _runs[count++] = new(low, high - low + 1, each);
            if (count == 0) return 0;
            double best = Rest(hand, 0);
            for (int i = 0; i < count; i++)
            {
                ulong left = hand - _runs[i].Cards;
                int slots = _runs[i].Each == 3 ? 2 * _runs[i].Length : 0;
                double cost = _runs[i].Cost, all = cost + Rest(left, slots);
                if (all < best) (best, planned, _plan[0]) = (all, 1, _runs[i]);
                for (int j = i; j < count; j++)
                {
                    ref readonly var second = ref _runs[j];
                    if (!Holds(left, second.Low, second.Length, second.Each)) continue;
                    all = cost + second.Cost + Rest(left - second.Cards, slots + (second.Each == 3 ? 2 * second.Length : 0));
                    if (all < best) (best, planned, _plan[0], _plan[1]) = (all, 2, _runs[i], second);
                }
            }
            return planned;
        }

        /// <summary>The cost of what is left as singles, pairs, threes and bombs, where threes carry away the lowest cards.</summary>
        static double Rest(ulong hand, int slots)
        {
            double cost = 0;
            for (ulong h = hand; h != 0; h >>= 4) if ((h & 15) == 3) slots += 2;
            for (int r = 0; hand != 0; r++, hand >>= 4)
            {
                int held = (int)(hand & 15);
                if (held == 3) cost += 0.8 - 0.05 * r;
                else if (held is 1 or 2)
                {
                    if (slots >= held) slots -= held;
                    else cost += 1 - (held == 1 ? SingleControl(r) : PairControl(r));
                }
            }
            return cost;
        }
    }

    /// <summary>The rest of a deal, played out quickly.</summary>
    sealed class Playout(RfGame g, int me)
    {
        readonly Leader _leader = new();
        readonly ulong[] _hands = new ulong[RfGame.Players];
        readonly int[] _left = new int[RfGame.Players];
        readonly bool[] _hasPlayed = new bool[RfGame.Players];

        /// <summary>Makes a play (<paramref name="cards"/>) and then plays the deal to its end; gives my score change from here on.</summary>
        public double Run(ulong cards, Play play, ulong[] hands)
        {
            for (int s = 0; s < RfGame.Players; s++)
            {
                _hands[s] = hands[s];
                _left[s] = g.Hands[s].Count;
                _hasPlayed[s] = g.CardsPlayed(s) > 0;
            }
            int turn = me, lastSeat = me, passes = 0;
            Play last = default;
            double score = 0;
            while (true)
            {
                if (cards != 0)
                {
                    _hands[turn] -= cards;
                    _left[turn] -= Size(cards);
                    _hasPlayed[turn] = true;
                    (last, lastSeat, passes) = (play, turn, 0);
                    if (_left[turn] == 0)
                    {
                        if (play.Kind == RfKind.Bomb) score += Bomb(turn);
                        if (turn != me) return score - RfGame.CardPenalty(_left[me], !_hasPlayed[me]);
                        for (int s = 0; s < RfGame.Players; s++) if (s != me) score += RfGame.CardPenalty(_left[s], !_hasPlayed[s]);
                        return score;
                    }
                }
                else if (++passes == RfGame.Players - 1 && last.Kind == RfKind.Bomb) score += Bomb(lastSeat);

                turn = RfGame.NextSeat(turn);
                int next = _left[RfGame.NextSeat(turn)];
                (cards, play) = passes == RfGame.Players - 1
                    ? _leader.Lead(_hands[turn], _left[turn], next, Math.Min(next, _left[(turn + 2) % RfGame.Players]))
                    : Answer(_hands[turn], last, next == 1);
            }
        }

        double Bomb(int seat) => seat == me ? RfGame.BombBonus * (RfGame.Players - 1) : -RfGame.BombBonus;
    }
}
