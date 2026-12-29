using System.Numerics;

namespace GameWeb.Games.BigTwo;

/// <summary>
/// The Difficult player's look-ahead. It deals the cards it can't see at random between the other players many
/// times, tries each of its best few plays on every one of those deals, plays each to the end, and keeps the
/// play that scores best on average. It only knows what a player at the table knows.
///
/// To be fast enough for a busy server the imagined players are simple: each splits its hand into plays once
/// (<see cref="Plan"/>), then leads and follows from that plan (<see cref="Playout"/>).
/// </summary>
static class BtExpert
{
    /// <summary>Random deals tried for each option.</summary>
    const int Samples = 100;

    /// <summary>How clearly (in standard errors) another option has to beat the first one to replace it.</summary>
    const double Doubt = 3.0;

    /// <summary>
    /// The best of <paramref name="options"/> (null = pass). The first is what the rules advise, and it stays unless
    /// another is better by more than luck of the deals would explain.
    /// </summary>
    public static BtCombo? Choose(BtGame g, int seat, IReadOnlyList<BtCombo?> options, Random rng)
    {
        if (options.Count == 1) return options[0];
        ulong hand = BtBot.MaskOf(g.Hands[seat]), known = hand | BtBot.MaskOf(g.Played);
        var hidden = Enumerable.Range(0, BtCards.Count).Where(c => (known >> c & 1) == 0).ToArray();
        // My own plan after each option is the same on every deal.
        var mine = options.Select(o => { var p = new Plan(g.Settings.LowStraights); p.Make(o is null ? hand : hand & ~BtBot.MaskOf(o.Cards)); return p; }).ToArray();
        var others = Enumerable.Range(0, BtGame.Players).Select(_ => new Plan(g.Settings.LowStraights)).ToArray();
        var playout = new Playout(g, seat);
        var gain = new double[options.Count];      // compared with the first option, on the same deals
        var squares = new double[options.Count];
        for (int k = 0; k < Samples; k++)
        {
            rng.Shuffle(hidden);
            int next = 0;
            for (int s = 0; s < BtGame.Players; s++)
            {
                if (s == seat) continue;
                ulong cards = 0;
                for (int n = g.Hands[s].Count; n > 0; n--) cards |= 1UL << hidden[next++];
                others[s].Make(cards);
            }
            double first = 0;
            for (int i = 0; i < options.Count; i++)
            {
                double score = playout.Run(options[i], others, mine[i]);
                if (i == 0) first = score;
                gain[i] += score - first;
                squares[i] += (score - first) * (score - first);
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

    /// <summary>One play of a plan. Only plays of the same size are compared, by <see cref="Strength"/>.</summary>
    /// <param name="Control">How likely it is to win its trick (<see cref="BtBot.StaticControl"/>).</param>
    internal readonly record struct Group(ulong Cards, int Size, int Strength, double Control)
    {
        public bool IsFullHouse => Size == 5 && Strength >> 6 == (int)BtKind.FullHouse;

        public static Group Of(BtCombo p) => new(BtBot.MaskOf(p.Cards), p.Cards.Count, StrengthOf(p), BtBot.StaticControl(p));

        public static int StrengthOf(BtCombo p) => p.IsFive ? FiveStrength(p.Kind, p.Key) : p.Key;

        public static int FiveStrength(BtKind kind, int key) => (int)kind * 64 + key;
    }

    /// <summary>The cheapest way to play the cards of one rank as singles, pairs and three of a kind, for every set of suits held.</summary>
    static readonly (double Cost, Group[] Plays)[] OneRank = MakeOneRank();

    static (double, Group[])[] MakeOneRank()
    {
        var table = new (double, Group[])[(BtCards.RankTwo + 1) * 16];
        for (int rank = 0; rank <= BtCards.RankTwo; rank++)
        {
            table[rank * 16] = (0, []);
            for (int suits = 1; suits < 16; suits++)
            {
                (double Cost, Group[] Plays) best = (double.MaxValue, []);
                for (int part = suits; part > 0; part = (part - 1) & suits)
                {
                    if (BitOperations.PopCount((uint)part) == 4) continue;
                    var play = Group.Of(BtCombos.Read(ToList((ulong)part << (rank * 4)))!);
                    var (restCost, rest) = table[rank * 16 + (suits & ~part)];
                    double cost = 1 - play.Control + restCost;
                    if (cost < best.Cost - 1e-9) best = (cost, [play, .. rest]);
                }
                table[rank * 16 + suits] = best;
            }
        }
        return table;
    }

    static List<int> ToList(ulong cards)
    {
        var list = new List<int>();
        for (; cards != 0; cards &= cards - 1) list.Add(BitOperations.TrailingZeroCount(cards));
        return list;
    }

    /// <summary>
    /// A hand split into as few plays as it can be, where a play that will probably win its trick costs less: the same
    /// plan as <see cref="BtBot.Planner"/> makes for a Medium player, found faster. A hand has at most two five-card
    /// plays; what they leave is split rank by rank.
    /// </summary>
    internal sealed class Plan(bool lowStraights = false)
    {
        public readonly Group[] Plays = new Group[BtGame.HandSize];
        public int Count;
        /// <summary>How many plays it needs, less the tricks they should win.</summary>
        public double Cost;
        readonly List<Group> _fives = [];

        public void Make(ulong hand)
        {
            FindFives(hand);
            double best = Rest(hand);
            int one = -1, two = -1;
            for (int i = 0; i < _fives.Count; i++)
            {
                var a = _fives[i];
                double cost = 1 - a.Control + Rest(hand & ~a.Cards);
                if (cost < best) (best, one, two) = (cost, i, -1);
                for (int j = i + 1; j < _fives.Count; j++)
                {
                    var b = _fives[j];
                    if ((a.Cards & b.Cards) != 0) continue;
                    cost = 2 - a.Control - b.Control + Rest(hand & ~a.Cards & ~b.Cards);
                    if (cost < best) (best, one, two) = (cost, i, j);
                }
            }
            Count = 0;
            Cost = best;
            foreach (int i in (ReadOnlySpan<int>)[one, two])
                if (i >= 0)
                {
                    Plays[Count++] = _fives[i];
                    hand &= ~_fives[i].Cards;
                }
            for (int rank = 0; rank <= BtCards.RankTwo; rank++)
                foreach (var p in OneRank[rank * 16 + (int)(hand >> (rank * 4) & 15)].Plays) Plays[Count++] = p;
        }

        static double Rest(ulong cards)
        {
            double cost = 0;
            for (int at = 0; cards != 0; cards >>= 4, at += 16) cost += OneRank[at + (int)(cards & 15)].Cost;
            return cost;
        }

        void Add(BtKind kind, int key, ulong cards) =>
            _fives.Add(new Group(cards, 5, Group.FiveStrength(kind, key), BtBot.FiveControl(kind, key)));

        const ulong EveryRank = 0x1111111111111;
        /// <summary>A-2-3-4-5 and 2-3-4-5-6 in one suit.</summary>
        const ulong AceToFive = 0x1100000000111, TwoToSix = 0x1000000001111;

        void FindFives(ulong hand)
        {
            _fives.Clear();
            if (BitOperations.PopCount(hand) < 5) return;
            // Below 0 the ranks before 3 are 2 (-1) and A (-2).
            for (int low = lowStraights ? -2 : 0; low + 4 <= BtCards.RankAce; low++) Straights(hand, low, 0, 0);
            for (int suit = 0; suit < 4; suit++)
            {
                ulong same = hand & (EveryRank << suit);
                if (BitOperations.PopCount(same) >= 5) Flushes(same, 0, 5);
            }
            for (int rank = 0; rank <= BtCards.RankTwo; rank++)
            {
                ulong three = hand & (15UL << (rank * 4));
                int held = BitOperations.PopCount(three);
                if (held < 3) continue;
                if (held == 4)
                    for (ulong m = hand & ~three; m != 0; m &= m - 1) Add(BtKind.FourOfAKind, rank, three | (m & (0 - m)));
                for (ulong skip = three; skip != 0; skip &= skip - 1)
                {
                    // All three, or each three of the four.
                    ulong triple = held == 3 ? three : three & ~(skip & (0 - skip));
                    for (int other = 0; other <= BtCards.RankTwo; other++)
                    {
                        ulong pair = hand & (15UL << (other * 4));
                        if (other == rank || BitOperations.PopCount(pair) < 2) continue;
                        for (ulong m = pair; m != 0; m &= m - 1)
                            for (ulong n = m & (m - 1); n != 0; n &= n - 1)
                                Add(BtKind.FullHouse, rank, triple | (m & (0 - m)) | (n & (0 - n)));
                    }
                    if (held == 3) break;
                }
            }
        }

        void Straights(ulong hand, int low, int step, ulong picked)
        {
            if (step == 5)
            {
                int topRank = low + 4, suit = BitOperations.TrailingZeroCount(picked >> (topRank * 4)) % 4, top = topRank * 4 + suit;
                Add((picked & ~(EveryRank << suit)) == 0 ? BtKind.StraightFlush : BtKind.Straight, BtCards.Power(top), picked);
                return;
            }
            int rank = low + step < 0 ? low + step + BtCards.RankTwo + 1 : low + step;
            for (ulong m = hand & (15UL << (rank * 4)); m != 0; m &= m - 1) Straights(hand, low, step + 1, picked | (m & (0 - m)));
        }

        /// <summary>Every five of these cards of one suit, except straight flushes, which are found as straights.</summary>
        void Flushes(ulong from, ulong picked, int more)
        {
            if (more == 0)
            {
                int top = 63 - BitOperations.LeadingZeroCount(picked), bottom = BitOperations.TrailingZeroCount(picked);
                bool straight = top - bottom == 16 && BtCards.Rank(top) <= BtCards.RankAce
                    || lowStraights && (picked >> (bottom % 4)) is AceToFive or TwoToSix;
                if (!straight) Add(BtKind.Flush, BtCards.Power(top), picked);
                return;
            }
            for (; BitOperations.PopCount(from) >= more; from &= from - 1) Flushes(from & (from - 1), picked | (from & (0 - from)), more - 1);
        }
    }

    /// <summary>The rest of a deal, played out quickly from everyone's plans.</summary>
    sealed class Playout(BtGame g, int me)
    {
        readonly Group[][] _plans = Enumerable.Range(0, BtGame.Players).Select(_ => new Group[BtGame.HandSize]).ToArray();
        readonly int[] _plays = new int[BtGame.Players];   // how many plays each plan still has
        readonly int[] _left = new int[BtGame.Players];
        int _turn, _lastSeat, _passes, _size, _strength;   // size 0: the player to move leads

        /// <summary>Plays <paramref name="first"/> (null = pass) and then the deal to its end; gives my score change.</summary>
        public double Run(BtCombo? first, Plan[] others, Plan mine)
        {
            for (int s = 0; s < BtGame.Players; s++)
            {
                var plan = s == me ? mine : others[s];
                Array.Copy(plan.Plays, _plans[s], plan.Count);
                _plays[s] = plan.Count;
                _left[s] = g.Hands[s].Count;
            }
            _turn = BtGame.NextSeat(me);
            _passes = 0;
            if (first is not null)
            {
                _left[me] -= first.Cards.Count;
                (_lastSeat, _size, _strength) = (me, first.Cards.Count, Group.StrengthOf(first));
            }
            else
            {
                (_lastSeat, _size, _strength) = (g.LastSeat, g.LastCombo!.Cards.Count, Group.StrengthOf(g.LastCombo));
                _passes = g.PassesInRow + 1;
                if (_passes >= BtGame.Players - 1) NewTrick();
            }

            while (_left[_lastSeat] > 0)
            {
                if (Next() is { } play)
                {
                    _left[_turn] -= play.Size;
                    (_lastSeat, _size, _strength, _passes) = (_turn, play.Size, play.Strength, 0);
                    _turn = BtGame.NextSeat(_turn);
                }
                else if (++_passes >= BtGame.Players - 1) NewTrick();
                else _turn = BtGame.NextSeat(_turn);
            }
            if (_lastSeat != me) return -BtGame.Penalty(_left[me]);
            double won = 0;
            for (int s = 0; s < BtGame.Players; s++) if (s != me) won += BtGame.Penalty(_left[s]);
            return won;
        }

        void NewTrick() => (_turn, _size, _passes) = (_lastSeat, 0, 0);

        /// <summary>The next play of the player to move, taken out of their plan; null to pass.</summary>
        Group? Next()
        {
            var plan = _plans[_turn].AsSpan(0, _plays[_turn]);
            int min = BtGame.HandSize;
            for (int s = 0; s < BtGame.Players; s++) if (s != _turn) min = Math.Min(min, _left[s]);
            bool mustPlayHighest = g.Settings.OneCardRule && _left[BtGame.NextSeat(_turn)] == 1;
            double early = Math.Clamp((min - 3) / 7.0, 0, 1);

            int pick = -1;
            double best = double.MaxValue;
            if (_size == 0)
            {
                for (int i = 0; i < plan.Length; i++)
                {
                    ref readonly var p = ref plan[i];
                    double cost = p.Control + 0.002 * p.Strength - 0.05 * p.Size;
                    // Don't lead what someone could go out on.
                    if (p.Size <= min && min <= 2) cost += 0.8 - 0.01 * p.Strength;
                    if (cost < best) (best, pick) = (cost, i);
                }
                return plan[pick].Size == 1 && mustPlayHighest ? TakeHighest() : Take(pick);
            }

            bool urgent = min <= 2;
            for (int i = 0; i < plan.Length; i++)
                if (plan[i].Size == _size && plan[i].Strength > _strength && plan[i].Strength < best) (best, pick) = (plan[i].Strength, i);
            if (pick >= 0 && (urgent || plan.Length <= 2 || plan[pick].Control * (1 + 0.6 * early) < 1 - 0.15 * early + 0.6 * (1 - early)))
                return _size == 1 && mustPlayHighest ? TakeHighest() : Take(pick);
            // Someone is nearly out: split anything to stop a single.
            if (_size == 1 && (urgent || mustPlayHighest))
                return BtCards.Power(HighestCard()) > _strength ? TakeHighest() : null;
            // Later in the deal it is worth splitting a pair, three of a kind or full house to get rid of cards.
            return pick < 0 && early < 0.8 && _size <= 2 ? Split() : null;
        }

        /// <summary>The lowest single or pair that wins and comes out of a pair, three of a kind or full house.</summary>
        Group? Split()
        {
            ulong cards = 0;
            int lowest = int.MaxValue;
            for (int i = 0; i < _plays[_turn]; i++)
            {
                var p = _plans[_turn][i];
                if (p.Size <= _size || p.Size == 5 && (_size == 1 || !p.IsFullHouse)) continue;
                for (ulong m = p.Cards; m != 0; m &= m - 1)
                {
                    int a = BitOperations.TrailingZeroCount(m), high = BtCards.Power(a);
                    if (high <= _strength || high >= lowest || BtCards.Rank(a) >= BtCards.RankAce) continue;
                    if (_size == 1) { (cards, lowest) = (1UL << a, high); continue; }
                    // The pair this card tops.
                    for (ulong n = p.Cards; n != 0; n &= n - 1)
                    {
                        int b = BitOperations.TrailingZeroCount(n);
                        if (BtCards.Rank(b) != BtCards.Rank(a) || BtCards.Power(b) >= high) continue;
                        (cards, lowest) = (1UL << a | 1UL << b, high);
                        break;
                    }
                }
            }
            return cards == 0 ? null : TakeCards(cards);
        }

        Group Take(int i)
        {
            var plan = _plans[_turn];
            var p = plan[i];
            plan[i] = plan[--_plays[_turn]];
            return p;
        }

        int HighestCard()
        {
            ulong all = 0;
            for (int i = 0; i < _plays[_turn]; i++) all |= _plans[_turn][i].Cards;
            // Within a rank the lowest number is the highest suit.
            int rank = (63 - BitOperations.LeadingZeroCount(all)) / 4;
            return BitOperations.TrailingZeroCount(all >> (rank * 4)) + rank * 4;
        }

        Group TakeHighest() => TakeCards(1UL << HighestCard());

        /// <summary>Plays a single or a pair out of one of the plan's plays; the rest falls back to pairs, threes and singles.</summary>
        Group TakeCards(ulong cards)
        {
            int i = 0;
            while ((_plans[_turn][i].Cards & cards) != cards) i++;
            ulong rest = Take(i).Cards & ~cards;
            for (int rank = 0; rest >> (rank * 4) != 0; rank++)
                foreach (var p in OneRank[rank * 16 + (int)(rest >> (rank * 4) & 15)].Plays) _plans[_turn][_plays[_turn]++] = p;
            int only = BitOperations.TrailingZeroCount(cards);
            int top = BtCards.Rank(only);
            return BitOperations.PopCount(cards) == 1
                ? OneRank[top * 16 + (1 << only % 4)].Plays[0]
                : Group.Of(BtCombos.Read(ToList(cards))!);
        }
    }
}
