using System.Numerics;

namespace GameWeb.Games.Tractor;

/// <summary>
/// The Difficult player's look-ahead. It deals the cards it can't see at random among the other players (and the kitty)
/// many times, tries each of its options on every one of those deals, plays each to the end with quick rules of thumb,
/// and keeps the option that works out best for its team. It only knows what a player at the table knows: the cards
/// played, who has run out of a suit, what was shown to declare trumps and, for the dealer, what was buried.
///
/// To be quick, the cards of each suit (and of trumps) are bits: one mask for the cards held at least once, another
/// for those held twice. Each kind of card has a slot in its group, lowest first.
/// </summary>
sealed class TrExpert
{
    /// <summary>Random deals tried for each option.</summary>
    const int Samples = 60;

    /// <summary>How clearly (in standard errors) another option has to beat the first one to replace it.</summary>
    const double Doubt = 1.0;

    const int Seats = TrGame.Players, Groups = TrCards.Groups, Trumps = TrCards.TrumpGroup;
    const int OffLevel = 12, TrumpLevel = 15, Small = 16, Big = 17;   // trump slots above the trump suit's own cards

    /// <summary>
    /// The best of <paramref name="options"/>. The first is what the rules of thumb advise, and it stays unless another
    /// is better by more than luck of the deals would explain.
    /// </summary>
    public static IReadOnlyList<int> Choose(TrGame g, int seat, IReadOnlyList<IReadOnlyList<int>> options, Random rng)
    {
        if (options.Count == 1) return options[0];
        var expert = new TrExpert(g, seat);
        var plays = options.Select(expert.ReadPlay).ToArray();
        var gain = new double[options.Count];      // compared with the first option, on the same deals
        var squares = new double[options.Count];
        for (int k = 0; k < Samples; k++)
        {
            expert.Deal(rng);
            double advised = 0;
            for (int i = 0; i < plays.Length; i++)
            {
                double score = expert.Run(plays[i]);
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

    /// <summary>
    /// Test hook: what the play-outs would do here if these were the hands, as real cards, and whether they think it takes
    /// the lead of the trick. It looks at every hand, so no player may use it.
    /// </summary>
    internal static (List<int> Cards, bool Leads) QuickPlay(TrGame g, int seat)
    {
        var expert = new TrExpert(g, seat);
        for (int s = 0; s < Seats; s++) foreach (int c in g.Hands[s]) expert.Add(expert.HandIn(expert._hands, s), c);
        bool leading = expert._led is null;
        var move = leading ? expert.Lead(seat)
            : expert.Follow(seat, expert._led!, expert._bestSeat, expert._bestTrump, expert._bestTop, expert._tablePoints, g.CurrentTrick.Count);
        var all = move.Rest ?? new uint[Groups * 2];
        if (move.Rest is null) (all[move.Group * 2], all[move.Group * 2 + 1]) = (move.Ones, move.Twos);
        var cards = g.Hands[seat].GroupBy(TrCards.Face).SelectMany(f =>
        {
            var (group, slot) = expert.Place(f.Key);
            return f.Take((int)(all[group * 2] >> slot & 1) + (int)(all[group * 2 + 1] >> slot & 1));
        }).ToList();
        return (cards, leading || expert.Takes(move, expert._led!, expert._bestTrump, expert._bestTop, out _));
    }

    // ------------------------------------------------------------------ what is known

    readonly TrGame _g;
    readonly TrTrump _trump;
    readonly int _me, _declarers;
    readonly List<int> _hidden = [];
    readonly int[] _room = new int[Seats];
    readonly bool[,] _void = new bool[Seats, Groups];
    readonly List<(int Seat, int Card)> _shown = [];

    // Per group: the points in each slot, and what each slot costs to give away (low: keep points; feed: give them).
    readonly uint[] _fives = new uint[Groups], _tens = new uint[Groups];
    readonly double[] _low = new double[Groups * 18], _feed = new double[Groups * 18];

    // The trick on the table when it is my turn.
    readonly Led? _led;
    readonly int _bestSeat, _bestTop, _tablePoints;
    readonly bool _bestTrump;

    public TrExpert(TrGame g, int seat)
    {
        (_g, _trump, _me, _declarers) = (g, g.Trump, seat, g.DeclarerTeam);
        for (int face = 0; face < 54; face++)
        {
            var (group, slot) = Place(face);
            int points = TrCards.Points(face);
            if (points == 5) _fives[group] |= 1u << slot;
            if (points == 10) _tens[group] |= 1u << slot;
            int order = _trump.Order(face), trump = group == Trumps ? 1 : 0;
            _low[group * 18 + slot] = order + points * 2.2 + 20 * trump;
            _feed[group * 18 + slot] = order * 0.2 - points * 3 + 15 * trump;
        }

        var seen = new HashSet<int>(g.Hands[seat].Concat(g.Played));
        if (seat == g.Dealer) seen.UnionWith(g.Kitty);
        for (int c = 0; c < TrCards.Count; c++) if (!seen.Contains(c)) _hidden.Add(c);
        for (int s = 0; s < Seats; s++) _room[s] = s == seat ? 0 : g.Hands[s].Count;
        ReadVoids();
        if (g.Declaration is { } d && d.Seat != seat && d.Seat != g.Dealer)
            foreach (int c in d.Cards) if (_hidden.Remove(c)) _shown.Add((d.Seat, c));

        _bestSeat = seat;
        if (g.CurrentTrick.Count > 0)
        {
            _led = LedOf(g.CurrentTrick[0].Cards);
            _bestSeat = g.TrickLeader();
            var best = ReadPlay(g.CurrentTrick.First(p => p.Seat == _bestSeat).Cards);
            _bestTrump = best.Group == Trumps;
            _bestTop = Top(best.Group, best.Ones, best.Twos, _led.Lengths);
            _tablePoints = g.CurrentTrick.Sum(p => TrCards.Points(p.Cards));
        }
    }

    /// <summary>Who has shown they are out of a suit (or of trumps) in this deal.</summary>
    void ReadVoids()
    {
        int start = _g.Log.Count - 1;
        while (start > 0 && _g.Log[start].Kind != TrLogKind.DealStart) start--;
        int led = -1;
        for (int i = start; i < _g.Log.Count; i++)
        {
            var entry = _g.Log[i];
            if (entry.Kind == TrLogKind.TrickWon) led = -1;
            if (entry.Kind != TrLogKind.Play) continue;
            if (led < 0) led = _trump.Group(entry.Cards![0]);
            else if (entry.Cards!.Any(c => _trump.Group(c) != led)) _void[entry.Seat, led] = true;
        }
    }

    (int Group, int Slot) Place(int card)
    {
        int group = _trump.Group(card), order = _trump.Order(card), value = TrCards.Value(card);
        if (group != Trumps) return (group, order);
        if (value == TrCards.BigJoker) return (group, Big);
        if (value == TrCards.SmallJoker) return (group, Small);
        if (value != _trump.Level) return (group, order);
        int suit = TrCards.Suit(card);
        if (_trump.NoTrump) return (group, OffLevel + suit);
        return (group, suit == _trump.Suit ? TrumpLevel : OffLevel + (suit > _trump.Suit ? suit - 1 : suit));
    }

    /// <summary>The order of a trump slot, or of any other slot (the same number).</summary>
    int OrderOf(int group, int slot) => group != Trumps || slot < OffLevel ? slot
        : _trump.NoTrump ? Math.Max(0, slot - TrumpLevel)
        : slot < TrumpLevel ? OffLevel : slot - 2;

    /// <summary>The slots of a group with a higher order than this one (−1 for all).</summary>
    uint Above(int group, int order)
    {
        if (order < 0) return ~0u;
        if (group != Trumps) return ~0u << (order + 1);
        if (_trump.NoTrump) return order >= 2 ? 0 : ~0u << (Small + order);
        return order < OffLevel ? ~0u << (order + 1) : ~0u << (order + 3);
    }

    /// <summary>Slots held twice, as a mask of orders (where pairs in a row are next to each other).</summary>
    uint PairOrders(int group, uint twos)
    {
        if (group != Trumps || twos < 1u << OffLevel) return twos;
        if (_trump.NoTrump) return ((twos >> OffLevel & 15) != 0 ? 1u : 0) | twos >> Small << 1;
        return twos & 0xFFF | ((twos >> OffLevel & 7) != 0 ? 1u << OffLevel : 0) | twos >> TrumpLevel << (OffLevel + 1);
    }

    /// <summary>The slot of a pair with this order.</summary>
    uint PairAt(int group, uint twos, int order)
    {
        if (group != Trumps) return 1u << order;
        if (_trump.NoTrump) return order > 0 ? 1u << (TrumpLevel + order) : Lowest(twos & 15u << OffLevel);
        return order < OffLevel ? 1u << order : order == OffLevel ? Lowest(twos & 7u << OffLevel) : 1u << (order + 2);
    }

    static uint Lowest(uint mask) => mask & (~mask + 1);
    static int Highest(uint mask) => 31 - BitOperations.LeadingZeroCount(mask);

    /// <summary>Where runs of this many orders start.</summary>
    static uint Runs(uint orders, int length)
    {
        for (int i = 1; i < length; i++) orders &= orders >> 1;
        return orders;
    }

    // ------------------------------------------------------------------ plays

    /// <summary>What was led: its group, how many cards, and the lengths of its tractors and pairs (a pair is 1), longest first.</summary>
    sealed record Led(int Group, int Count, int[] Lengths, int Pairs);

    static readonly int[][] OneUnit = [[], .. Enumerable.Range(1, 16).Select(n => new[] { n })];

    /// <summary>Cards given up in a turn. Ones and Twos are for the main group; any others are in Rest.</summary>
    struct Move
    {
        public int Group;
        public uint Ones, Twos;
        public uint[]? Rest;   // Groups × 2, only for plays of mixed suits
    }

    Led LedOf(IReadOnlyList<int> cards)
    {
        var lengths = TrPlays.Shape(cards, _trump)!.Units.Where(u => u.Kind != TrUnitKind.Single).Select(u => u.Pairs).ToArray();
        return new Led(_trump.Group(cards[0]), cards.Count, lengths, lengths.Sum());
    }

    Move ReadPlay(IReadOnlyList<int> cards)
    {
        var all = new uint[Groups * 2];
        foreach (int c in cards) Add(all, c);
        int group = _trump.Group(cards[0]);
        bool mixed = cards.Any(c => _trump.Group(c) != group);
        return mixed ? new Move { Group = -1, Rest = all } : new Move { Group = group, Ones = all[group * 2], Twos = all[group * 2 + 1] };
    }

    void Add(Span<uint> hand, int card)
    {
        var (group, slot) = Place(card);
        uint bit = 1u << slot;
        if ((hand[group * 2] & bit) != 0) hand[group * 2 + 1] |= bit;
        hand[group * 2] |= bit;
    }

    /// <summary>The order that decides whether these cards win: their longest tractor, pair or single of the led kind. −1 when they don't have the shape.</summary>
    int Top(int group, uint ones, uint twos, int[] lengths)
    {
        if (lengths.Length == 0) return OrderOf(group, Highest(ones));
        if (lengths.Length > 1 && BitOperations.PopCount(twos) < lengths.Sum()) return -1;
        uint runs = Runs(PairOrders(group, twos), lengths[0]);
        return runs == 0 ? -1 : Highest(runs) + lengths[0] - 1;
    }

    int Points(int group, uint ones, uint twos) =>
        5 * (BitOperations.PopCount(ones & _fives[group]) + BitOperations.PopCount(twos & _fives[group])) +
        10 * (BitOperations.PopCount(ones & _tens[group]) + BitOperations.PopCount(twos & _tens[group]));

    // ------------------------------------------------------------------ dealing what can't be seen

    readonly uint[] _dealt = new uint[Seats * Groups * 2];
    readonly uint[] _hands = new uint[Seats * Groups * 2];
    readonly int[] _open = new int[Seats];
    int _kittyPoints;

    Span<uint> HandIn(uint[] hands, int seat) => hands.AsSpan(seat * Groups * 2, Groups * 2);

    /// <summary>A random deal of the hidden cards that fits what the table has seen.</summary>
    void Deal(Random rng)
    {
        Array.Clear(_dealt);
        foreach (int c in _g.Hands[_me]) Add(HandIn(_dealt, _me), c);
        _room.CopyTo(_open, 0);
        foreach (var (seat, card) in _shown)
        {
            Add(HandIn(_dealt, seat), card);
            _open[seat]--;
        }
        var cards = _hidden.ToArray();
        rng.Shuffle(cards);
        int kitty = cards.Length - _open.Sum();
        _kittyPoints = 0;
        if (kitty == 0) _kittyPoints = TrCards.Points(_g.Kitty);
        else
        {
            // The dealer buries low cards of plain suits far more often than trumps, points or aces.
            var keys = cards.Select(c => (_trump.IsTrump(c) ? 30 : _trump.Order(c)) + TrCards.Points(c) * 1.5 + (TrCards.Value(c) == 14 ? 8 : 0) + rng.NextDouble() * 22).ToArray();
            Array.Sort(keys, cards);
            for (int i = 0; i < kitty; i++) _kittyPoints += TrCards.Points(cards[i]);
            cards = cards[kitty..];
            rng.Shuffle(cards);
        }
        // Cards that the fewest players can hold go first.
        var choices = new int[Groups];
        for (int group = 0; group < Groups; group++)
            for (int s = 0; s < Seats; s++) if (s != _me && !_void[s, group]) choices[group]++;
        foreach (int c in cards.OrderBy(c => choices[_trump.Group(c)]))
        {
            int group = _trump.Group(c), total = 0;
            for (int s = 0; s < Seats; s++) if (!_void[s, group]) total += _open[s];
            bool any = total == 0;   // no one it fits has room left: give it to someone else
            if (any) total = _open.Sum();
            int pick = rng.Next(total), to = 0;
            for (int s = 0; s < Seats; s++)
            {
                if (_open[s] == 0 || (!any && _void[s, group])) continue;
                to = s;
                if ((pick -= _open[s]) < 0) break;
            }
            _open[to]--;
            Add(HandIn(_dealt, to), c);
        }
    }

    // ------------------------------------------------------------------ playing it out

    /// <summary>Makes my play and then plays the deal to its end; gives how good that is for my team.</summary>
    double Run(in Move mine)
    {
        _dealt.CopyTo(_hands, 0);
        int turn = _me, played = _g.CurrentTrick.Count, best = _bestSeat, bestTop = _bestTop, trickPoints = _tablePoints;
        bool bestTrump = _bestTrump;
        var led = _led;
        int points = _g.DefenderPoints;
        int cardsLeft = _g.Hands[_me].Count;
        var move = mine;
        while (true)
        {
            trickPoints += Remove(turn, move);
            if (played == 0)
            {
                led = LedFrom(move);
                (best, bestTrump, bestTop) = (turn, led.Group == Trumps, Top(led.Group, move.Ones, move.Twos, led.Lengths));
            }
            else if (Takes(move, led!, bestTrump, bestTop, out int top)) (best, bestTrump, bestTop) = (turn, move.Group == Trumps, top);
            if (++played == Seats)
            {
                bool defenders = TrGame.TeamOf(best) != _declarers;
                if (defenders) points += trickPoints;
                cardsLeft -= led!.Count;
                if (cardsLeft == 0)
                {
                    if (defenders) points += _kittyPoints * (led.Lengths.Length == 0 ? 2 : led.Lengths[0] == 1 ? 4 : 8);
                    double value = Value(points);
                    return TrGame.TeamOf(_me) == _declarers ? -value : value;
                }
                (turn, played, trickPoints, led) = (best, 0, 0, null);
                move = Lead(turn);
            }
            else
            {
                turn = TrGame.NextSeat(turn);
                move = Follow(turn, led!, best, bestTrump, bestTop, trickPoints, played);
            }
        }
    }

    /// <summary>Does this play beat the best one of the trick so far?</summary>
    bool Takes(in Move move, Led led, bool bestTrump, int bestTop, out int top)
    {
        top = -1;
        bool trump = move.Group == Trumps;
        if (move.Rest is not null || (move.Group != led.Group && !trump) || (bestTrump && !trump)) return false;
        top = Top(move.Group, move.Ones, move.Twos, led.Lengths);
        return top >= 0 && (trump && !bestTrump || top > bestTop);
    }

    /// <summary>What a deal's points are worth to the defenders: every point a little, and each level it decides a lot more.</summary>
    static double Value(int points) =>
        Math.Min(points, 220) + (points >= 80 ? 40 : 0) + (points > 0 ? 10 : 0) + (points >= 40 ? 15 : 0) + (points >= 120 ? 15 : 0) + (points >= 160 ? 15 : 0) + (points >= 200 ? 15 : 0);

    Led LedFrom(in Move m)
    {
        int count = BitOperations.PopCount(m.Ones) + BitOperations.PopCount(m.Twos);
        int pairs = BitOperations.PopCount(m.Twos);
        if (pairs == 0) return new Led(m.Group, count, OneUnit[0], 0);
        uint orders = PairOrders(m.Group, m.Twos);
        if (count == 2 * pairs && Runs(orders, pairs) != 0) return new Led(m.Group, count, OneUnit[pairs], pairs);
        // A throw: its tractors and pairs, longest first.
        var lengths = new List<int>();
        int left = pairs;
        while (left > 0)
        {
            int length = left;
            while (length > 1 && Runs(orders, length) == 0) length--;
            uint runs = Runs(orders, length);
            lengths.Add(length);
            if (runs != 0) orders &= ~(((1u << length) - 1) << Highest(runs));
            left -= length;
        }
        return new Led(m.Group, count, [.. lengths], pairs);
    }

    /// <summary>Takes a play out of a hand; gives the points in it.</summary>
    int Remove(int seat, in Move m)
    {
        var hand = HandIn(_hands, seat);
        if (m.Rest is null) return Take(hand, m.Group, m.Ones, m.Twos);
        int points = 0;
        for (int group = 0; group < Groups; group++) if (m.Rest[group * 2] != 0) points += Take(hand, group, m.Rest[group * 2], m.Rest[group * 2 + 1]);
        return points;
    }

    int Take(Span<uint> hand, int group, uint ones, uint twos)
    {
        ref uint one = ref hand[group * 2];
        ref uint two = ref hand[group * 2 + 1];
        one &= ~(twos | ones & ~two);
        two &= ~ones;
        return Points(group, ones, twos);
    }

    /// <summary>The cards of a group the other three hold between them: at least one, and both.</summary>
    (uint Ones, uint Twos) Out(int seat, int group)
    {
        uint ones = 0, twos = 0;
        for (int s = 0; s < Seats; s++)
        {
            if (s == seat) continue;
            var hand = HandIn(_hands, s);
            twos |= hand[group * 2 + 1] | ones & hand[group * 2];
            ones |= hand[group * 2];
        }
        return (ones, twos);
    }

    Move Lead(int seat)
    {
        var hand = HandIn(_hands, seat);
        // 1. Sure winners in the plain suits: the biggest first, then those with the most points.
        Move pick = default;
        int bestWorth = -1;
        for (int group = 0; group < Trumps; group++)
        {
            uint ones = hand[group * 2], twos = hand[group * 2 + 1];
            if (ones == 0) continue;
            var (outOnes, outTwos) = Out(seat, group);
            int top = Highest(ones);
            if (outOnes >> (top + 1) == 0)
            {
                uint bit = 1u << top;
                int worth = Points(group, bit, 0);
                if (worth > bestWorth) (bestWorth, pick) = (worth, new Move { Group = group, Ones = bit });
            }
            if (twos == 0) continue;
            int pair = Highest(twos);
            if (outTwos >> (pair + 1) != 0) continue;
            int low = pair;
            while (low > 0 && (twos >> (low - 1) & 1) != 0) low--;
            uint run = (1u << (pair - low + 1)) - 1 << low;
            int value = 40 * (pair - low + 1) + Points(group, run, run);
            if (value > bestWorth) (bestWorth, pick) = (value, new Move { Group = group, Ones = run, Twos = run });
        }
        if (bestWorth >= 0) return pick;

        // 2. A declarer with many trumps draws the others'.
        uint trumps = hand[Trumps * 2], trumpPairs = hand[Trumps * 2 + 1];
        int mine = BitOperations.PopCount(trumps) + BitOperations.PopCount(trumpPairs);
        var (outTrumps, _) = Out(seat, Trumps);
        if (TrGame.TeamOf(seat) == _declarers && mine >= 6 && outTrumps != 0)
        {
            if (trumpPairs != 0)
            {
                uint orders = PairOrders(Trumps, trumpPairs);
                int top = Highest(orders), low = top;
                while (low > 0 && (orders >> (low - 1) & 1) != 0) low--;
                uint cards = 0;
                for (int o = low; o <= top; o++) cards |= PairAt(Trumps, trumpPairs, o);
                return new Move { Group = Trumps, Ones = cards, Twos = cards };
            }
            int high = Highest(trumps);
            if ((outTrumps & Above(Trumps, OrderOf(Trumps, high))) == 0) return new Move { Group = Trumps, Ones = 1u << high };
        }

        // 3. A low card without points, from the shortest plain suit; 4. the lowest trump.
        double least = double.MaxValue;
        for (int group = 0; group < Trumps; group++)
        {
            uint ones = hand[group * 2], twos = hand[group * 2 + 1];
            if (ones == 0) continue;
            int count = BitOperations.PopCount(ones) + BitOperations.PopCount(twos);
            uint bit = Cheapest(group, ones, _low, out double cost);
            cost += count * 1.5 + ((twos & bit) != 0 ? 3 : 0);
            if (cost < least) (least, pick) = (cost, new Move { Group = group, Ones = bit });
        }
        return least < double.MaxValue ? pick : new Move { Group = Trumps, Ones = Cheapest(Trumps, trumps, _low, out _) };
    }

    static uint Cheapest(int group, uint cards, double[] costs, out double cost)
    {
        cost = double.MaxValue;
        uint best = 0;
        for (; cards != 0; cards &= cards - 1)
        {
            int slot = BitOperations.TrailingZeroCount(cards);
            double c = costs[group * 18 + slot];
            if (c < cost) (cost, best) = (c, 1u << slot);
        }
        return best;
    }

    Move Follow(int seat, Led led, int best, bool bestTrump, int bestTop, int trickPoints, int played)
    {
        var hand = HandIn(_hands, seat);
        int group = led.Group;
        uint ones = hand[group * 2], twos = hand[group * 2 + 1];
        int have = BitOperations.PopCount(ones) + BitOperations.PopCount(twos);
        bool last = played == Seats - 1;
        bool ours = TrGame.TeamOf(best) == TrGame.TeamOf(seat);
        int bestGroup = bestTrump ? Trumps : group;
        bool feed = false;
        if (ours)
        {
            feed = last;
            if (!last)
            {
                // Can the one still to play after me beat my partner?
                var (outOnes, outTwos) = Out(seat, bestGroup);
                feed = led.Lengths.Length == 0 ? (outOnes & Above(bestGroup, bestTop)) == 0
                    : Runs(PairOrders(bestGroup, outTwos) & (~0u << (bestTop + 1)), 1) == 0;
            }
        }
        else if (have >= led.Count && bestGroup == group)
        {
            if (Winner(group, ones, twos, led, bestTop, last, out var win) && (last || Worth(seat, group, win, led, trickPoints, played))) return win;
        }
        else if (have == 0 && group != Trumps)
        {
            uint trumps = hand[Trumps * 2], pairs = hand[Trumps * 2 + 1];
            if (BitOperations.PopCount(trumps) + BitOperations.PopCount(pairs) >= led.Count && (trickPoints > 0 || !last) &&
                Winner(Trumps, trumps, pairs, led, bestTrump ? bestTop : -1, last, out var ruff)) return ruff;
        }
        var costs = feed ? _feed : _low;
        if (have >= led.Count)
        {
            Low(group, ones, twos, led, costs, out uint o, out uint t);
            return new Move { Group = group, Ones = o, Twos = t };
        }
        if (led.Count == 1)
        {
            // Out of the suit: the cheapest card anywhere.
            double least = double.MaxValue;
            Move pick = default;
            for (int g = 0; g < Groups; g++)
            {
                if (hand[g * 2] == 0) continue;
                uint bit = Cheapest(g, hand[g * 2], costs, out double cost);
                if (cost < least) (least, pick) = (cost, new Move { Group = g, Ones = bit });
            }
            return pick;
        }
        // All I have of the suit, and the cheapest others.
        var rest = new uint[Groups * 2];
        rest[group * 2] = ones;
        rest[group * 2 + 1] = twos;
        for (int k = have; k < led.Count; k++)
        {
            double least = double.MaxValue;
            int from = 0;
            uint card = 0;
            for (int g = 0; g < Groups; g++)
            {
                uint left = hand[g * 2] & ~(rest[g * 2] & ~hand[g * 2 + 1]) & ~rest[g * 2 + 1];
                if (g == group || left == 0) continue;
                uint bit = Cheapest(g, left, costs, out double cost);
                if (cost < least) (least, from, card) = (cost, g, bit);
            }
            if ((rest[from * 2] & card) != 0) rest[from * 2 + 1] |= card;
            rest[from * 2] |= card;
        }
        // All from one group after all, which can still win if they are trumps?
        for (int g = 0; g < Groups; g++)
            if (BitOperations.PopCount(rest[g * 2]) + BitOperations.PopCount(rest[g * 2 + 1]) == led.Count)
                return new Move { Group = g, Ones = rest[g * 2], Twos = rest[g * 2 + 1] };
        return new Move { Group = -1, Rest = rest };
    }

    /// <summary>Not last to play: is a winning play likely enough to hold, or the trick worth a try?</summary>
    bool Worth(int seat, int group, in Move win, Led led, int trickPoints, int played)
    {
        var (outOnes, outTwos) = Out(seat, group);
        int top = Top(group, win.Ones, win.Twos, led.Lengths);
        bool sure = led.Lengths.Length == 0 ? (outOnes & Above(group, top)) == 0 : (PairOrders(group, outTwos) & (~0u << (top + 1))) == 0;
        return sure || played == 2 || trickPoints >= 10;
    }

    /// <summary>Cards of the led shape that beat <paramref name="over"/>: the cheapest when that is enough, else the highest single.</summary>
    bool Winner(int group, uint ones, uint twos, Led led, int over, bool last, out Move win)
    {
        win = default;
        if (led.Count == 1)
        {
            uint higher = ones & Above(group, over);
            if (higher == 0) return false;
            // Last to play: bring points along if they win. Otherwise a plain suit's highest, or a low trump.
            uint pointed = last ? higher & (_tens[group] | _fives[group]) : 0;
            uint bit = pointed != 0 ? 1u << Highest(pointed) : last || group == Trumps ? Lowest(higher) : 1u << Highest(higher);
            win = new Move { Group = group, Ones = bit };
            return true;
        }
        uint pickOnes = 0, pickTwos = 0, pairs = twos;
        for (int i = 0; i < led.Lengths.Length; i++)
        {
            int length = led.Lengths[i];
            uint runs = Runs(PairOrders(group, pairs), length);
            if (i == 0 && over >= 0) runs &= over + 2 - length > 0 ? ~0u << (over + 2 - length) : ~0u;
            if (runs == 0) return false;
            int low = BitOperations.TrailingZeroCount(runs);
            for (int o = low; o < low + length; o++) pickTwos |= PairAt(group, pairs, o);
            pairs &= ~pickTwos;
        }
        pickOnes = pickTwos;
        for (int k = 2 * led.Pairs; k < led.Count; k++)
        {
            uint left = ones & ~(pickOnes & ~twos) & ~pickTwos;
            if (left == 0) return false;
            // Only singles were thrown: one of them has to be higher than the best so far.
            uint bit = led.Pairs == 0 && k == 0 ? Lowest(left & Above(group, over)) : Cheapest(group, left, _low, out _);
            if (bit == 0) return false;
            if ((pickOnes & bit) != 0) pickTwos |= bit;
            pickOnes |= bit;
        }
        win = new Move { Group = group, Ones = pickOnes, Twos = pickTwos };
        return true;
    }

    /// <summary>The cheapest cards of the led suit the rules allow: a tractor and pairs if they were led and I have them, then singles.</summary>
    void Low(int group, uint ones, uint twos, Led led, double[] costs, out uint pickOnes, out uint pickTwos)
    {
        pickOnes = pickTwos = 0;
        if (led.Count == 1)
        {
            pickOnes = Cheapest(group, ones, costs, out _);
            return;
        }
        int pairs = Math.Min(led.Pairs, BitOperations.PopCount(twos));
        if (pairs > 0 && led.Lengths[0] >= 2 && Runs(PairOrders(group, twos), led.Lengths[0]) is > 0 and var runs)
        {
            int low = BitOperations.TrailingZeroCount(runs);
            for (int o = low; o < low + led.Lengths[0]; o++) pickTwos |= PairAt(group, twos, o);
            pairs -= led.Lengths[0];
        }
        for (; pairs > 0; pairs--) pickTwos |= Cheapest(group, twos & ~pickTwos, costs, out _);
        pickOnes = pickTwos;
        for (int k = 2 * BitOperations.PopCount(pickTwos); k < led.Count; k++)
        {
            uint left = ones & ~(pickOnes & ~twos) & ~pickTwos;
            uint bit = Cheapest(group, left, costs, out _);
            if ((pickOnes & bit) != 0) pickTwos |= bit;
            pickOnes |= bit;
        }
    }
}
