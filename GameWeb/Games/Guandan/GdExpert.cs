namespace GameWeb.Games.Guandan;

/// <summary>
/// The Difficult player's look-ahead. It deals the cards it can't see at random between the other players many
/// times, tries each of its best few plays on every one of those deals, plays each to the end of the round, and
/// keeps the play that wins the most levels on average. It only knows what a player at the table knows.
///
/// To be fast enough for a busy server the imagined players are simple: each splits its hand into plays once
/// (<see cref="Plan"/>), then leads and follows from that plan (<see cref="Playout"/>).
/// </summary>
static class GdExpert
{
    /// <summary>Random deals tried for each option.</summary>
    const int Samples = 120;

    /// <summary>How clearly (in standard errors) another option has to beat the first one to replace it.</summary>
    const double Doubt = 1.5;

    /// <summary>
    /// The best of <paramref name="options"/> (null = pass). The first is what the rules advise, and it stays unless
    /// another is better by more than luck of the deals would explain.
    /// </summary>
    public static GdCombo? Choose(GdGame g, int seat, IReadOnlyList<GdCombo?> options, Random rng)
    {
        if (options.Count == 1) return options[0];
        var hand = g.Hands[seat];
        var known = new bool[GdCards.Count];
        foreach (var c in hand) known[c] = true;
        foreach (var c in g.Played) known[c] = true;
        var hidden = Enumerable.Range(0, GdCards.Count).Where(c => !known[c]).ToArray();
        // My own plan after each option is the same on every deal.
        var mine = options.Select(o =>
        {
            var p = new Plan(g.Level);
            p.Make(o is null ? hand.ToArray() : hand.Where(c => !o.Cards.Contains(c)).ToArray());
            return p;
        }).ToArray();
        var others = Enumerable.Range(0, GdGame.Players).Select(_ => new Plan(g.Level)).ToArray();
        var playout = new Playout(g, seat);
        var gain = new double[options.Count];      // compared with the first option, on the same deals
        var squares = new double[options.Count];
        for (int k = 0; k < Samples; k++)
        {
            rng.Shuffle(hidden);
            int next = 0;
            for (int s = 0; s < GdGame.Players; s++)
            {
                if (s == seat) continue;
                others[s].Make(hidden.AsSpan(next, g.Hands[s].Count));
                next += g.Hands[s].Count;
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

    /// <summary>One play of a plan. Only plays of the same kind are compared, by <see cref="Strength"/>; every bomb is of one kind here.</summary>
    /// <param name="Control">How likely it is to win its trick.</param>
    internal readonly record struct Group(GdKind Kind, int Size, int Strength, double Control)
    {
        public bool IsBomb => Kind == GdKind.Bomb;

        public static Group Of(GdCombo p) => p.IsBomb
            ? Bomb(p.Cards.Count, p.BombTier, p.Rank)
            : new(p.Kind, p.Cards.Count, p.Rank, p.Kind <= GdKind.FullHouse ? OfAKindControl[Math.Min((int)p.Kind, 2), p.Rank] : RunControl(p.Rank));

        public static Group Bomb(int size, int tier, int rank) => new(GdKind.Bomb, size, tier * 32 + rank, 1);

        /// <summary>One to three cards of the same value.</summary>
        public static Group Same(int count, int order) => new((GdKind)(count - 1), count, order, OfAKindControl[count - 1, order]);
    }

    /// <summary>For singles, pairs and threes, by how the value ranks (2 to the big joker).</summary>
    static readonly double[,] OfAKindControl = MakeControl();

    static double[,] MakeControl()
    {
        var table = new double[3, GdCards.BigJoker + 1];
        for (int n = 0; n < 3; n++)
            for (int order = 2; order <= GdCards.BigJoker; order++)
                table[n, order] = order switch
                {
                    GdCards.BigJoker => 0.95,
                    GdCards.SmallJoker => n == 0 ? 0.7 : 0.9,
                    GdCards.LevelOrder => 0.5 + 0.12 * n,
                    14 => 0.25 + 0.15 * n,
                    _ => Math.Max(0, (order - 8) * 0.03 * (1 + n)),
                };
        return table;
    }

    static double RunControl(int top) => Math.Max(0, (top - 6) * 0.07);

    /// <summary>What a bomb adds to the cost of a hand: it takes a trick for the play it uses up.</summary>
    const double BombCost = 0.15;

    /// <summary>
    /// A hand split into as few plays as it can be, where a play that will probably win its trick costs less. Quicker
    /// and rougher than <see cref="GdBot.Cost"/>: bombs of a kind are kept whole, at most three runs are taken out, and
    /// the wild cards go on last, to the threes first.
    /// </summary>
    internal sealed class Plan(int level)
    {
        public readonly Group[] Plays = new Group[GdGame.HandSize + 1];
        public int Count;

        // Values are numbered 0 (2) to 12 (A).
        readonly int[] _held = new int[13];
        readonly int[] _suits = new int[4];
        readonly (int Start, int Length, int Each)[] _runs = new (int, int, int)[48];
        readonly int[] _best = new int[3];
        int _runCount;

        public void Make(ReadOnlySpan<int> cards)
        {
            Array.Clear(_held);
            Array.Clear(_suits);
            Count = 0;
            int wilds = 0, small = 0, big = 0;
            foreach (int c in cards)
            {
                int v = GdCards.Value(c);
                if (v == GdCards.SmallJoker) { small++; continue; }
                if (v == GdCards.BigJoker) { big++; continue; }
                if (GdCards.IsWild(c, level)) { wilds++; continue; }
                _held[v - 2]++;
                _suits[GdCards.Suit(c)] |= 1 << (v - 2);
            }
            if (small == 2 && big == 2) Plays[Count++] = Group.Bomb(4, 100, 0);
            else
            {
                if (small > 0) Plays[Count++] = Group.Same(small, GdCards.SmallJoker);
                if (big > 0) Plays[Count++] = Group.Same(big, GdCards.BigJoker);
            }
            StraightFlush();
            FindRuns();
            _best.AsSpan().Fill(-1);
            double best = Rest();
            for (int i = 0; i < _runCount; i++)
            {
                if (!Use(i, 1)) continue;
                double one = RunCost(i), cost = one + Rest();
                if (cost < best) (best, _best[0], _best[1]) = (cost, i, -1);
                for (int j = i; j < _runCount; j++)
                {
                    if (!Use(j, 1)) continue;
                    cost = one + RunCost(j) + Rest();
                    if (cost < best) (best, _best[0], _best[1]) = (cost, i, j);
                    Use(j, -1);
                }
                Use(i, -1);
            }
            for (int k = 0; k < 2; k++) if (_best[k] >= 0) Use(_best[k], 1);
            if (_best[1] >= 0)
            {
                best = Rest();
                for (int i = 0; i < _runCount; i++)
                {
                    if (!Use(i, 1)) continue;
                    double cost = RunCost(i) + Rest();
                    if (cost < best) (best, _best[2]) = (cost, i);
                    Use(i, -1);
                }
                if (_best[2] >= 0) Use(_best[2], 1);
            }
            foreach (int i in _best)
            {
                if (i < 0) continue;
                var (start, length, each) = _runs[i];
                int top = start + length + 1;   // the natural value of its highest card
                Plays[Count++] = new Group(each == 1 ? GdKind.Straight : each == 2 ? GdKind.Tube : GdKind.Plate, length * each, top, RunControl(top));
            }

            for (; wilds > 0; wilds--)
            {
                int to = Fullest();
                if (to >= 0) _held[to]++;
                else Plays[Count++] = Group.Same(1, GdCards.LevelOrder);
            }
            for (int v = 0; v < 13; v++)
                if (_held[v] is > 0 and var n)
                {
                    int order = GdCards.Order(v + 2, level);
                    Plays[Count++] = n <= 3 ? Group.Same(n, order) : Group.Bomb(n, n * 2 + (n >= 6 ? 2 : 0), order);
                }
        }

        /// <summary>Where a wild card helps most: on three of a kind (a bomb), then on a bomb, a pair or a single.</summary>
        int Fullest()
        {
            int best = -1, bestWorth = 0;
            for (int v = 0; v < 13; v++)
            {
                if (_held[v] == 0) continue;
                int worth = (_held[v] switch { 3 => 4, >= 4 => 3, 2 => 2, _ => 1 }) * 32 + GdCards.Order(v + 2, level);
                if (worth > bestWorth) (best, bestWorth) = (v, worth);
            }
            return best;
        }

        /// <summary>Takes out one natural straight flush, if that costs the rest of the hand little.</summary>
        void StraightFlush()
        {
            double best = Rest() + 0.3;
            int bestStart = -2;
            for (int suit = 0; suit < 4; suit++)
                for (int start = -1; start <= 8; start++)
                {
                    int need = start < 0 ? 0b1_0000_0000_1111 : 0b11111 << start;
                    if ((_suits[suit] & need) != need) continue;
                    Shift(start, -1);
                    double cost = BombCost + Rest();
                    if (cost < best) (best, bestStart) = (cost, start);
                    Shift(start, 1);
                }
            if (bestStart < -1) return;
            Shift(bestStart, -1);
            Plays[Count++] = Group.Bomb(5, 11, bestStart + 6);

            void Shift(int start, int by)
            {
                for (int p = start; p < start + 5; p++) _held[p < 0 ? 12 : p] += by;
            }
        }

        void FindRuns()
        {
            _runCount = 0;
            foreach (var (length, each) in ((int, int)[])[(5, 1), (3, 2), (2, 3)])
                for (int start = -1; start + length <= 13; start++)
                {
                    bool ok = true;
                    for (int p = start; p < start + length && ok; p++) ok = _held[p < 0 ? 12 : p] is < 4 and var n && n >= each;
                    if (ok) _runs[_runCount++] = (start, length, each);
                }
        }

        /// <summary>Takes a run's cards out (or puts them back, with −1); false when they aren't there.</summary>
        bool Use(int run, int times)
        {
            var (start, length, each) = _runs[run];
            if (times > 0)
                for (int p = start; p < start + length; p++) if (_held[p < 0 ? 12 : p] < each) return false;
            for (int p = start; p < start + length; p++) _held[p < 0 ? 12 : p] -= each * times;
            return true;
        }

        double RunCost(int run) => 1 - RunControl(_runs[run].Start + _runs[run].Length + 1);

        /// <summary>The cost of what is held, as singles, pairs, threes and bombs. Each three takes a pair along.</summary>
        double Rest()
        {
            double cost = 0;
            int threes = 0, pairs = 0;
            for (int v = 0; v < 13; v++)
            {
                int n = _held[v];
                if (n == 0) continue;
                if (n >= 4) { cost += BombCost; continue; }
                cost += 1 - OfAKindControl[n - 1, v + 2 == level ? GdCards.LevelOrder : v + 2];
                if (n == 3) threes++;
                else if (n == 2) pairs++;
            }
            return cost - 0.95 * Math.Min(threes, pairs);
        }
    }

    /// <summary>The rest of a round, played out quickly from everyone's plans.</summary>
    sealed class Playout(GdGame g, int me)
    {
        readonly Group[][] _plans = Enumerable.Range(0, GdGame.Players).Select(_ => new Group[GdGame.HandSize + 1]).ToArray();
        readonly int[] _plays = new int[GdGame.Players];   // how many plays each plan still has
        readonly int[] _left = new int[GdGame.Players];
        readonly int _passesBefore = PassesSoFar(g);
        int _turn, _lastSeat, _passes, _strength, _size;
        GdKind _kind;
        bool _leading;

        static int PassesSoFar(GdGame g)
        {
            int passes = 0;
            if (g.LastCombo is not null)
                for (int s = (g.LastSeat + 1) % GdGame.Players; s != g.CurrentSeat; s = (s + 1) % GdGame.Players)
                    if (g.Hands[s].Count > 0) passes++;
            return passes;
        }

        /// <summary>Plays <paramref name="first"/> (null = pass) and then the round to its end; gives the levels my team wins, or loses (below 0).</summary>
        public double Run(GdCombo? first, Plan[] others, Plan mine)
        {
            for (int s = 0; s < GdGame.Players; s++)
            {
                var plan = s == me ? mine : others[s];
                Array.Copy(plan.Plays, _plans[s], plan.Count);
                _plays[s] = plan.Count;
                _left[s] = g.Hands[s].Count;
            }
            int winner = g.FinishOrder.Count > 0 ? g.FinishOrder[0] : -1, finished = g.FinishOrder.Count;
            _turn = me;
            _passes = _passesBefore;
            _leading = g.LastCombo is null;
            if (g.LastCombo is { } last)
            {
                var group = Group.Of(last);
                (_lastSeat, _kind, _size, _strength) = (g.LastSeat, group.Kind, group.Size, group.Strength);
            }
            Group? play = first is null ? null : Group.Of(first);
            while (true)
            {
                if (play is { } p)
                {
                    _left[_turn] -= p.Size;
                    (_lastSeat, _kind, _size, _strength, _passes, _leading) = (_turn, p.Kind, p.Size, p.Strength, 0, false);
                    if (_left[_turn] == 0)
                    {
                        finished++;
                        if (winner < 0) winner = _turn;
                        // The round ends when both partners are out: the winner's partner's place decides the levels.
                        if (_left[GdGame.PartnerOf(_turn)] == 0)
                            return (GdGame.TeamOf(winner) == GdGame.TeamOf(me) ? 1 : -1)
                                * (GdGame.TeamOf(_turn) != GdGame.TeamOf(winner) ? 1 : finished == 2 ? 3 : 2);
                    }
                    _turn = Next(_turn);
                }
                else
                {
                    int active = 0;
                    for (int s = 0; s < GdGame.Players; s++) if (s != _lastSeat && _left[s] > 0) active++;
                    if (++_passes >= active)
                    {
                        // Everyone else passed: the last player leads, or their partner if they have gone out.
                        int partner = GdGame.PartnerOf(_lastSeat);
                        _turn = _left[_lastSeat] > 0 ? _lastSeat : _left[partner] > 0 ? partner : Next(_lastSeat);
                        (_leading, _passes) = (true, 0);
                    }
                    else _turn = Next(_turn);
                }
                play = _leading ? Lead() : Follow();
            }
        }

        int Next(int seat)
        {
            do seat = (seat + 1) % GdGame.Players; while (_left[seat] == 0);
            return seat;
        }

        /// <summary>The fewest cards an opponent of the player to move still holds.</summary>
        int OpponentLow()
        {
            int a = _left[(_turn + 1) % 4], b = _left[(_turn + 3) % 4];
            return a == 0 ? b : b == 0 ? a : Math.Min(a, b);
        }

        Group Lead()
        {
            var plan = _plans[_turn].AsSpan(0, _plays[_turn]);
            int low = OpponentLow(), partner = _left[GdGame.PartnerOf(_turn)];
            int weak = 0;
            foreach (ref readonly var p in plan) if (p.Control < 0.6) weak++;
            int pick = -1;
            double best = double.MaxValue;
            for (int i = 0; i < plan.Length; i++)
            {
                ref readonly var p = ref plan[i];
                double cost = p.Control + 0.01 * (p.IsBomb ? 0 : p.Strength) - 0.05 * p.Size;
                if (p.IsBomb) cost += 1.5;
                // One weak play left: win with the strong ones first, and go out on it.
                if (weak <= 1 && plan.Length > 1) cost = p.Control < 0.6 ? 5 : p.IsBomb ? 1 : 0;
                // Don't lead what an opponent could go out on; do lead what the partner could.
                if (p.Size <= 2 && low <= 2 && p.Size <= low) cost += 1.2 - 0.05 * p.Strength;
                else if (partner is 1 or 2 && p.Size == partner) cost -= 1;
                if (cost < best) (best, pick) = (cost, i);
            }
            return plan[pick].Kind == GdKind.Triple ? WithPair(pick) : Take(_turn, pick);
        }

        Group? Follow()
        {
            var plan = _plans[_turn].AsSpan(0, _plays[_turn]);
            int low = OpponentLow();
            bool partners = GdGame.TeamOf(_lastSeat) == GdGame.TeamOf(_turn);
            var kind = _kind == GdKind.FullHouse ? GdKind.Triple : _kind;
            int pick = -1, bomb = -1;
            for (int i = 0; i < plan.Length; i++)
            {
                ref readonly var p = ref plan[i];
                if (p.Kind == kind && p.Strength > _strength && (pick < 0 || p.Strength < plan[pick].Strength)) pick = i;
                if (p.IsBomb && _kind != GdKind.Bomb && (bomb < 0 || p.Strength < plan[bomb].Strength)) bomb = i;
            }
            if (_kind == GdKind.Bomb) (bomb, pick) = (pick, -1);
            if (pick >= 0 && _kind == GdKind.FullHouse && LowestPair(pick) < 0) pick = -1;
            if (partners)
            {
                // Leave the partner's trick alone, unless this is my way out.
                int only = pick >= 0 ? pick : bomb;
                return only >= 0 && plan.Length <= 2 && (plan.Length == 1 || _kind == GdKind.FullHouse && only == pick) ? Answer(only) : null;
            }

            bool urgent = low <= 2 || _left[_lastSeat] <= 4;
            if (pick >= 0 && (urgent || plan.Length <= 4 || plan[pick].Control < 0.45 || _strength >= 11 || low <= 10)) return Answer(pick);
            if (pick < 0 && _size <= 2 && _kind is GdKind.Single or GdKind.Pair && Split(urgent) is { } part) return part;
            if (bomb >= 0 && (urgent || low <= 7 || plan.Length <= 4)) return Take(_turn, bomb);
            return null;
        }

        Group Answer(int i) => _kind == GdKind.FullHouse && _plans[_turn][i].Kind == GdKind.Triple ? WithPair(i) : Take(_turn, i);

        int LowestPair(int except)
        {
            int pick = -1;
            for (int i = 0; i < _plays[_turn]; i++)
                if (i != except && _plans[_turn][i].Kind == GdKind.Pair && (pick < 0 || _plans[_turn][i].Strength < _plans[_turn][pick].Strength)) pick = i;
            return pick;
        }

        /// <summary>Three of a kind, with the lowest pair when there is one.</summary>
        Group WithPair(int i)
        {
            var three = _plans[_turn][i];
            int pair = LowestPair(i);
            if (pair < 0) return Take(_turn, i);
            // The later one goes first: taking a play moves the last one into its place.
            Take(_turn, Math.Max(i, pair));
            Take(_turn, Math.Min(i, pair));
            return new Group(GdKind.FullHouse, 5, three.Strength, three.Control);
        }

        /// <summary>A single or pair out of a pair or three of a kind, the lowest that wins.</summary>
        Group? Split(bool urgent)
        {
            var plan = _plans[_turn];
            int pick = -1;
            for (int i = 0; i < _plays[_turn]; i++)
                if (plan[i].Kind is GdKind.Pair or GdKind.Triple && plan[i].Size > _size && plan[i].Strength > _strength
                    && (pick < 0 || plan[i].Strength < plan[pick].Strength)) pick = i;
            if (pick < 0 || !urgent && plan[pick].Strength < 13) return null;
            var from = plan[pick];
            plan[pick] = Group.Same(from.Size - _size, from.Strength);
            return Group.Same(_size, from.Strength);
        }

        Group Take(int seat, int i)
        {
            var plan = _plans[seat];
            var p = plan[i];
            plan[i] = plan[--_plays[seat]];
            return p;
        }
    }
}
