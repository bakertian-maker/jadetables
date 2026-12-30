using System.Numerics;

namespace GameWeb.Games.TienLen;

/// <summary>
/// The Difficult player's look-ahead. It deals the cards it can't see at random between the other players many
/// times, tries each of its best few plays on every one of those deals, plays each to the end, and keeps the
/// play that scores best on average: places, chops, being frozen and 2s left in hand all count. It only knows what a
/// player at the table knows.
///
/// To be fast enough for a busy server the imagined players are simple: each splits its hand into plays once
/// (<see cref="Plan"/>), then leads and follows from that plan (<see cref="Playout"/>).
/// </summary>
static class TlExpert
{
    /// <summary>Random deals tried for each option.</summary>
    const int Samples = 120;

    /// <summary>How clearly (in standard errors) another option has to beat the first one to replace it.</summary>
    const double Doubt = 1.5;

    /// <summary>
    /// The best of <paramref name="options"/> (null = pass). The first is what the rules advise, and it stays unless
    /// another is better by more than luck of the deals would explain.
    /// </summary>
    public static TlCombo? Choose(TlGame g, int seat, IReadOnlyList<TlCombo?> options, Random rng)
    {
        if (options.Count == 1) return options[0];
        ulong hand = MaskOf(g.Hands[seat]), known = hand | MaskOf(g.Played);
        // Players who have gone out hold nothing, but a frozen player's cards are never seen: they take their share of the deal.
        var hidden = Enumerable.Range(0, TlCards.Count).Where(c => (known >> c & 1) == 0).ToArray();
        // My own plan after each option is the same on every deal.
        var mine = options.Select(o => { var p = new Plan(); p.Make(o is null ? hand : hand & ~MaskOf(o.Cards)); return p; }).ToArray();
        var others = Enumerable.Range(0, TlGame.Players).Select(_ => new Plan()).ToArray();
        var playout = new Playout(g, seat);
        var gain = new double[options.Count];      // compared with the first option, on the same deals
        var squares = new double[options.Count];
        for (int k = 0; k < Samples; k++)
        {
            rng.Shuffle(hidden);
            int next = 0;
            for (int s = 0; s < TlGame.Players; s++)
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

    /// <summary>Cards as bits, numbered by <see cref="TlCards.Power"/>: a higher bit is a higher card.</summary>
    internal static ulong MaskOf(IEnumerable<int> cards)
    {
        ulong m = 0;
        foreach (int c in cards) m |= 1UL << TlCards.Power(c);
        return m;
    }

    static int Top(ulong cards) => 63 - BitOperations.LeadingZeroCount(cards);
    static ulong Lowest(ulong cards) => cards & (0 - cards);

    /// <summary>What a player left with these 2s pays for them, or loses when they are chopped: a red one costs double.</summary>
    static int TwosValue(ulong cards)
    {
        uint twos = (uint)(cards >> (TlCards.RankTwo * 4)) & 15;
        return BitOperations.PopCount(twos) + BitOperations.PopCount(twos & 12);
    }

    /// <summary>One play of a plan.</summary>
    /// <param name="BombClass">As <see cref="TlCombo.BombClass"/>; 0 for other plays.</param>
    /// <param name="Control">How likely it is to win its trick.</param>
    internal readonly record struct Group(TlKind Kind, ulong Cards, int Size, int Key, int BombClass, double Control)
    {
        public static Group Of(TlCombo p) => Of(p.Kind, MaskOf(p.Cards));

        public static Group Of(TlKind kind, ulong cards)
        {
            int size = BitOperations.PopCount(cards), top = Top(cards);
            int bomb = kind == TlKind.Quad ? 2 : kind == TlKind.PairRun ? (size == 6 ? 1 : size / 2) : 0;
            return new Group(kind, cards, size, kind == TlKind.Quad ? top / 4 : top, bomb, ControlOf(kind, size, top));
        }

        /// <summary>One to four cards of a rank.</summary>
        public static Group Same(ulong cards) => Of((TlKind)(BitOperations.PopCount(cards) - 1), cards);

        public bool Beats(in Group last)
        {
            if (Kind == last.Kind && Size == last.Size) return Key > last.Key;
            if (BombClass == 0) return false;
            if (last.BombClass > 0) return BombClass > last.BombClass;
            if (last.Key / 4 != TlCards.RankTwo) return false;
            return last.Size == 1 || (last.Size == 2 ? BombClass >= 2 : BombClass >= 4);
        }
    }

    static double ControlOf(TlKind kind, int size, int top)
    {
        int rank = top / 4;
        return kind switch
        {
            TlKind.Single => rank switch { TlCards.RankTwo => 0.6 + 0.1 * (top % 4), TlCards.RankAce => 0.35, 10 => 0.15, _ => 0 },
            TlKind.Pair => rank switch { TlCards.RankTwo => 0.95, TlCards.RankAce => 0.5, 10 => 0.25, 9 => 0.1, _ => 0 },
            TlKind.Triple => 0.3 + 0.05 * rank,
            TlKind.Straight => Math.Min(0.9, 0.1 + 0.08 * (size - 3) + 0.25 * rank / 11.0),
            _ => 0.95,
        };
    }

    /// <summary>
    /// A hand split into as few plays as it can be, where a play that will probably win its trick costs less: close to
    /// the plan <see cref="TlBot"/> makes for a Medium player, found faster. It takes out at most three straights or
    /// runs of pairs; what they leave is split rank by rank.
    /// </summary>
    internal sealed class Plan
    {
        public readonly Group[] Plays = new Group[TlGame.HandSize];
        public int Count;
        readonly (int Low, int Length, int Each)[] _runs = new (int, int, int)[80];
        int _runCount;

        public void Make(ulong hand)
        {
            Count = 0;
            if (hand == 0) return;
            FindRuns(hand);
            double best = Rest(hand);
            int one = -1, two = -1, three = -1;
            for (int i = 0; i < _runCount; i++)
            {
                if (Take(hand, i) is not (> 0 and var first)) continue;
                ulong left = hand & ~first;
                double cost = CostOf(i, first), all = cost + Rest(left);
                if (all < best) (best, one, two, three) = (all, i, -1, -1);
                for (int j = i; j < _runCount; j++)
                {
                    if (Take(left, j) is not (> 0 and var second)) continue;
                    all = cost + CostOf(j, second) + Rest(left & ~second);
                    if (all < best) (best, one, two, three) = (all, i, j, -1);
                }
            }
            if (one >= 0) hand &= ~Add(hand, one);
            if (two >= 0)
            {
                hand &= ~Add(hand, two);
                best = Rest(hand);
                for (int i = 0; i < _runCount; i++)
                    if (Take(hand, i) is > 0 and var last && CostOf(i, last) + Rest(hand & ~last) is var cost && cost < best) (best, three) = (cost, i);
                if (three >= 0) hand &= ~Add(hand, three);
            }
            for (int rank = 0; rank <= TlCards.RankTwo; rank++)
                if ((hand & (15UL << (rank * 4))) is > 0 and var same) Plays[Count++] = Group.Same(same);
        }

        ulong Add(ulong hand, int run)
        {
            ulong cards = Take(hand, run);
            Plays[Count++] = Group.Of(_runs[run].Each == 1 ? TlKind.Straight : TlKind.PairRun, cards);
            return cards;
        }

        double CostOf(int run, ulong cards) =>
            1 - ControlOf(_runs[run].Each == 1 ? TlKind.Straight : TlKind.PairRun, _runs[run].Length * _runs[run].Each, Top(cards));

        void FindRuns(ulong hand)
        {
            _runCount = 0;
            for (int each = 1; each <= 2; each++)
                for (int low = 0; low <= TlCards.RankAce - 2; low++)
                    for (int high = low; high <= TlCards.RankAce && BitOperations.PopCount(hand >> (high * 4) & 15) >= each; high++)
                        if (high - low >= 2) _runs[_runCount++] = (low, high - low + 1, each);
        }

        /// <summary>The lowest cards that make this run, or 0 when some are missing.</summary>
        ulong Take(ulong hand, int run)
        {
            var (low, length, each) = _runs[run];
            ulong cards = 0;
            for (int rank = low; rank < low + length; rank++)
            {
                ulong same = hand & (15UL << (rank * 4));
                if (same == 0) return 0;
                ulong card = Lowest(same);
                cards |= card;
                if (each == 1) continue;
                if ((same &= ~card) == 0) return 0;
                cards |= Lowest(same);
            }
            return cards;
        }

        static double Rest(ulong cards)
        {
            double cost = 0;
            for (ulong left = cards; left != 0;)
            {
                int rank = BitOperations.TrailingZeroCount(left) / 4;
                ulong same = left & (15UL << (rank * 4));
                left &= ~same;
                cost += 1 - ControlOf((TlKind)(BitOperations.PopCount(same) - 1), 1, Top(same));
            }
            return cost;
        }
    }

    /// <summary>The rest of a deal, played out quickly from everyone's plans.</summary>
    sealed class Playout(TlGame g, int me)
    {
        readonly Group[][] _plans = Enumerable.Range(0, TlGame.Players).Select(_ => new Group[TlGame.HandSize]).ToArray();
        readonly int[] _plays = new int[TlGame.Players];   // how many plays each plan still has
        readonly int[] _left = new int[TlGame.Players];
        readonly bool[] _in = new bool[TlGame.Players], _passed = new bool[TlGame.Players], _hasPlayed = new bool[TlGame.Players];
        int _turn, _lastSeat;
        bool _leading;
        Group _last;

        /// <summary>Plays <paramref name="first"/> (null = pass) and then the deal to its end; gives my score change from here on.</summary>
        public double Run(TlCombo? first, Plan[] others, Plan mine)
        {
            int stillIn = 0, finished = g.Out.Count;
            for (int s = 0; s < TlGame.Players; s++)
            {
                var plan = s == me ? mine : others[s];
                Array.Copy(plan.Plays, _plans[s], plan.Count);
                _plays[s] = plan.Count;
                _left[s] = g.Hands[s].Count;
                _in[s] = !g.IsOut(s);
                _passed[s] = g.HasPassed(s);
                _hasPlayed[s] = g.CardsPlayed(s) > 0;
                if (_in[s]) stillIn++;
            }
            _turn = me;
            _leading = g.LastCombo is null;
            if (g.LastCombo is { } last) (_lastSeat, _last) = (g.LastSeat, Group.Of(last));
            double score = 0;
            bool won = false;
            Group? play = first is null ? null : Group.Of(first);
            while (true)
            {
                if (play is { } p)
                {
                    if (!_leading && p.BombClass > 0 && (_last.BombClass > 0 || _last.Key / 4 == TlCards.RankTwo))
                    {
                        int points = _last.BombClass > 0 ? 3 : TwosValue(_last.Cards);
                        if (_turn == me) score += points;
                        else if (_lastSeat == me) score -= points;
                    }
                    _left[_turn] -= p.Size;
                    _hasPlayed[_turn] = true;
                    (_last, _lastSeat, _leading) = (p, _turn, false);
                    if (_left[_turn] == 0)
                    {
                        _in[_turn] = false;
                        stillIn--;
                        if (_turn == me)
                        {
                            score += TlGame.PlaceScores[finished];
                            won = finished == 0;
                            if (!won) return score;   // the rest is between the others
                        }
                        if (++finished == 1)
                            for (int s = 0; s < TlGame.Players; s++)
                                if (_in[s] && !_hasPlayed[s])
                                {
                                    // Frozen: out, last, and paying the winner more.
                                    _in[s] = false;
                                    stillIn--;
                                    if (s == me) return score + TlGame.PlaceScores[^1] - TlGame.FrozenPenalty - Stuck(me);
                                    if (won) score += TlGame.FrozenPenalty;
                                }
                        if (stillIn <= 1)
                        {
                            if (won)
                                for (int s = 0; s < TlGame.Players; s++) score += _left[s] > 0 ? Stuck(s) : 0;
                            else score += TlGame.PlaceScores[finished] - Stuck(me);
                            return score;
                        }
                    }
                }
                else _passed[_turn] = true;
                Advance();
                play = Next();
            }
        }

        /// <summary>What a player pays for the 2s and fours of a kind still in hand.</summary>
        int Stuck(int seat)
        {
            int points = 0;
            for (int i = 0; i < _plays[seat]; i++)
            {
                ref readonly var p = ref _plans[seat][i];
                points += p.Kind == TlKind.Quad && p.Key != TlCards.RankTwo ? 3 : TwosValue(p.Cards);
            }
            return points;
        }

        void Advance()
        {
            for (int k = 1; k < TlGame.Players; k++)
            {
                int s = (_turn + k) % TlGame.Players;
                if (s == _lastSeat) break;
                if (_in[s] && !_passed[s]) { _turn = s; return; }
            }
            // The trick is over: the last player to play leads, or if they're out, the next player still in.
            int leader = _lastSeat;
            while (!_in[leader]) leader = TlGame.NextSeat(leader);
            Array.Clear(_passed);
            (_turn, _leading) = (leader, true);
        }

        /// <summary>The next play of the player to move, taken out of their plan; null to pass.</summary>
        Group? Next()
        {
            var plan = _plans[_turn].AsSpan(0, _plays[_turn]);
            int min = TlGame.HandSize;
            for (int s = 0; s < TlGame.Players; s++) if (s != _turn && _in[s]) min = Math.Min(min, _left[s]);
            double early = Math.Clamp((min - 3) / 7.0, 0, 1);

            int pick = -1;
            double best = double.MaxValue;
            if (_leading)
            {
                int weak = 0;
                foreach (ref readonly var p in plan) if (p.Control < 0.6) weak++;
                for (int i = 0; i < plan.Length; i++)
                {
                    ref readonly var p = ref plan[i];
                    double cost = p.Control * (0.4 + 0.6 * early) + 0.002 * p.Key - 0.05 * p.Size + (p.BombClass > 0 ? 0.3 : 0);
                    // One weak play left: win with the strong ones first, and go out on it.
                    if (weak <= 1 && plan.Length > 1 && p.Control < 0.6) cost += 3;
                    // Don't lead what someone could go out on.
                    if (p.Size <= min && min <= 2) cost += 0.8 - 0.01 * p.Key;
                    if (cost < best) (best, pick) = (cost, i);
                }
                return Take(pick);
            }

            for (int i = 0; i < plan.Length; i++)
            {
                ref readonly var p = ref plan[i];
                double cost = p.BombClass * 100 + p.Key;
                if (cost < best && p.Beats(_last)) (best, pick) = (cost, i);
            }
            bool urgent = min <= 2 || !_hasPlayed[_turn] && min <= 4;
            if (pick >= 0 && (urgent || plan.Length <= 2 || plan[pick].BombClass > 0
                || plan[pick].Control * (1 + 0.6 * early) < 1 - 0.15 * early + 0.6 * (1 - early)))
                return Take(pick);
            if (pick >= 0 || _last.Size > 2 || _last.BombClass > 0) return null;
            // Split a pair, three of a kind or straight to follow a single or a pair.
            return urgent || early < 0.8 ? Split(urgent) : null;
        }

        /// <summary>The lowest single or pair that wins and comes out of a bigger play.</summary>
        Group? Split(bool urgent)
        {
            ulong cards = 0;
            int lowest = int.MaxValue, from = -1;
            for (int i = 0; i < _plays[_turn]; i++)
            {
                ref readonly var p = ref _plans[_turn][i];
                if (p.Size <= _last.Size || p.BombClass > 0 || p.Kind == TlKind.Straight && (_last.Size == 2 || !urgent && p.Size == 3)) continue;
                // From a straight only its top card, or the straight falls apart.
                for (ulong m = p.Kind == TlKind.Straight ? 1UL << Top(p.Cards) : p.Cards; m != 0; m &= m - 1)
                {
                    int top = BitOperations.TrailingZeroCount(m);
                    if (top <= _last.Key || top >= lowest || !urgent && top / 4 >= TlCards.RankAce) continue;
                    if (_last.Size == 1) (cards, lowest, from) = (1UL << top, top, i);
                    else if ((p.Cards & ((1UL << top) - 1)) is > 0 and var below) (cards, lowest, from) = (1UL << top | Lowest(below), top, i);
                }
            }
            if (from < 0) return null;
            var whole = Take(from);
            ulong rest = whole.Cards & ~cards;
            if (whole.Kind == TlKind.Straight && whole.Size > 3) _plans[_turn][_plays[_turn]++] = Group.Of(TlKind.Straight, rest);
            else
                while (rest != 0)
                {
                    ulong same = rest & (15UL << (BitOperations.TrailingZeroCount(rest) / 4 * 4));
                    _plans[_turn][_plays[_turn]++] = Group.Same(same);
                    rest &= ~same;
                }
            return Group.Same(cards);
        }

        Group Take(int i)
        {
            var plan = _plans[_turn];
            var p = plan[i];
            plan[i] = plan[--_plays[_turn]];
            return p;
        }
    }
}
