namespace GameWeb.Games.TienLen;

public enum TlPhase { Playing, DealOver, MatchOver }

public enum TlActionType { Play, Pass, Ready }

public sealed record TlAction(TlActionType Type, IReadOnlyList<int>? Cards = null);

public sealed class TlSettings
{
    /// <summary>How many deals make a match.</summary>
    public int Deals { get; init; } = 8;
}

/// <summary>What one seat did in the current trick: played cards, or passed.</summary>
public sealed record TlTrickAction(bool Passed, TlCombo? Combo);

/// <summary>Ways to win a deal on the spot, before any card is played (tới trắng).</summary>
public enum TlInstant { None, FourTwos, Dragon, SixPairs, FivePairRun }

/// <summary>A bomb beat 2s or another bomb: the player who was beaten pays the bomber.</summary>
public sealed record TlChop(int Chopper, int Victim, int Points, TlCombo Beaten, TlCombo Bomb);

/// <summary>A player finished the deal with cards worth a penalty in hand (2s, four of a kind).</summary>
public sealed record TlStuck(int Seat, int Points, IReadOnlyList<int> Cards);

/// <summary>How a deal ended.</summary>
/// <param name="Places">Seats from first to last.</param>
/// <param name="Frozen">Players who hadn't played a card when the first player went out (cóng).</param>
/// <param name="Changes">Score change this deal, all items included.</param>
public sealed record TlDealResult(
    IReadOnlyList<int> Places, TlInstant Instant, int InstantSeat, bool[] Frozen,
    IReadOnlyList<TlChop> Chops, IReadOnlyList<TlStuck> Stuck,
    int[] PlacePoints, int[] Changes, int[] ScoresAfter,
    IReadOnlyList<IReadOnlyList<int>> Hands, bool MatchOver);

public enum TlLogKind { DealStart, Play, Pass, Chop, Out, Frozen, Instant, DealOver }

public sealed record TlLogEntry(TlLogKind Kind, int Seat, int Value = 0, TlCombo? Combo = null, int Other = -1);

/// <summary>
/// One Tiến lên (Southern rules, Tiến lên miền Nam) match for four players:
/// <list type="bullet">
/// <item>13 cards each. Cards rank 3 lowest up to A, then 2; suits ♠ &lt; ♣ &lt; ♦ &lt; ♥.</item>
/// <item>Plays: single, pair, three or four of a kind, a straight of 3+ ranks in a row, or 3+ pairs in a
/// row (no 2s in straights or runs). Beat a play with a higher one of the same kind and size.</item>
/// <item>Bombs: three pairs in a row or four of a kind beat a single 2; four of a kind or four pairs in a
/// row beat a pair of 2s; a stronger bomb beats a weaker one. The beaten player pays (black 2 = 1,
/// red 2 = 2, a bomb = 3).</item>
/// <item>A player who passes sits out the rest of that trick. When everyone else has passed, the last
/// player to play leads again (if they have gone out, the next player still in leads).</item>
/// <item>The first deal is led by the holder of 3♠, who must play it; later deals by the last deal's winner.</item>
/// <item>Play goes on until three players are out. Places score +3, +1, −1, −3. A player who hadn't
/// played a card when the first went out is "frozen": out at once, last, and pays 3 more. Players left
/// with 2s or four of a kind pay for them.</item>
/// <item>Four 2s, all twelve ranks 3–A, six pairs, or five pairs in a row dealt to one player wins the deal on the spot.</item>
/// </list>
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class TlGame
{
    public const int Players = 4;
    public const int HandSize = 13;
    public static readonly int[] PlaceScores = [3, 1, -1, -3];
    public const int FrozenPenalty = 3;
    public const int InstantWin = 3;   // from each other player

    readonly Random _rng;
    readonly List<TlLogEntry> _log = [];
    readonly List<int> _out = [];
    readonly List<TlChop> _chops = [];
    readonly bool[] _frozen = new bool[Players];
    readonly int[] _played = new int[Players];
    readonly bool[] _passed = new bool[Players];
    readonly int[] _deltas = new int[Players];

    public TlGame(TlSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        for (int s = 0; s < Players; s++) Hands[s] = [];
    }

    public TlSettings Settings { get; }
    public TlPhase Phase { get; private set; }
    public int DealNumber { get; private set; }
    public int[] Scores { get; } = new int[Players];
    public List<int>[] Hands { get; } = new List<int>[Players];
    public int CurrentSeat { get; private set; }
    public TlCombo? LastCombo { get; private set; }
    public int LastSeat { get; private set; } = -1;
    public TlTrickAction?[] Trick { get; } = new TlTrickAction?[Players];
    /// <summary>True until the opening play of the match, which must include 3♠.</summary>
    public bool MustPlayThreeOfSpades { get; private set; }
    public List<int> Played { get; } = [];
    public bool[] Ready { get; } = new bool[Players];
    public TlDealResult? LastResult { get; private set; }
    public IReadOnlyList<int> Winners { get; private set; } = [];
    public IReadOnlyList<TlLogEntry> Log => _log;
    public int PhaseVersion { get; private set; }
    /// <summary>Seats out of this deal, in order.</summary>
    public IReadOnlyList<int> Out => _out;
    public bool IsOut(int seat) => _out.Contains(seat) || _frozen[seat];
    public bool IsFrozen(int seat) => _frozen[seat];
    /// <summary>Has this seat passed in the current trick (and so sits it out)?</summary>
    public bool HasPassed(int seat) => _passed[seat];
    public int CardsPlayed(int seat) => _played[seat];

    public static int NextSeat(int seat) => (seat + 1) % Players;

    public void StartMatch()
    {
        DealNumber = 0;
        Array.Clear(Scores);
        Winners = [];
        LastResult = null;
        StartDeal(leader: null);
    }

    /// <summary>Test hook: a deal with fixed hands. With no leader, whoever holds 3♠ leads and must play it.</summary>
    internal void StartWithHands(List<int>[] hands, int? leader = null)
    {
        DealNumber++;
        ResetDeal();
        for (int s = 0; s < Players; s++) Hands[s] = TlCards.SortForDisplay(hands[s]);
        BeginPlay(leader);
    }

    void ResetDeal()
    {
        Played.Clear();
        Array.Clear(Trick);
        Array.Clear(Ready);
        Array.Clear(_frozen);
        Array.Clear(_played);
        Array.Clear(_passed);
        Array.Clear(_deltas);
        _out.Clear();
        _chops.Clear();
        LastCombo = null;
        LastSeat = -1;
    }

    void StartDeal(int? leader)
    {
        DealNumber++;
        ResetDeal();
        var pack = TlCards.ShuffledPack(_rng);
        for (int s = 0; s < Players; s++)
            Hands[s] = TlCards.SortForDisplay(pack.Skip(s * HandSize).Take(HandSize));
        BeginPlay(leader);
    }

    void BeginPlay(int? leader)
    {
        MustPlayThreeOfSpades = leader is null;
        int first = leader ?? Array.FindIndex(Hands, h => h.Contains(TlCards.ThreeOfSpades));
        _log.Add(new TlLogEntry(TlLogKind.DealStart, first, DealNumber));
        Phase = TlPhase.Playing;
        CurrentSeat = first;
        PhaseVersion++;
        // Dealt a winning hand: the deal ends before anyone plays.
        for (int k = 0; k < Players; k++)
        {
            int s = (first + k) % Players;
            var instant = InstantWinOf(Hands[s]);
            if (instant != TlInstant.None)
            {
                _log.Add(new TlLogEntry(TlLogKind.Instant, s, (int)instant));
                EndDeal(instant, s);
                return;
            }
        }
    }

    /// <summary>A hand that wins on the spot: four 2s, all twelve ranks 3–A, six pairs (four of a kind counts as two), or five pairs in a row.</summary>
    public static TlInstant InstantWinOf(IReadOnlyList<int> hand)
    {
        var byRank = TlCombos.ByRank(hand);
        if (byRank.TryGetValue(TlCards.RankTwo, out var twos) && twos.Count == 4) return TlInstant.FourTwos;
        if (Enumerable.Range(0, TlCards.RankAce + 1).All(byRank.ContainsKey)) return TlInstant.Dragon;
        if (byRank.Values.Sum(l => l.Count / 2) >= 6) return TlInstant.SixPairs;
        int run = 0;
        for (int r = 0; r <= TlCards.RankAce; r++)
        {
            run = byRank.TryGetValue(r, out var l) && l.Count >= 2 ? run + 1 : 0;
            if (run >= 5) return TlInstant.FivePairRun;
        }
        return TlInstant.None;
    }

    public bool Apply(int seat, TlAction action)
    {
        if (seat is < 0 or >= Players) return false;
        return (Phase, action.Type) switch
        {
            (TlPhase.Playing, TlActionType.Play) => DoPlay(seat, action.Cards ?? []),
            (TlPhase.Playing, TlActionType.Pass) => DoPass(seat),
            (TlPhase.DealOver, TlActionType.Ready) => DoReady(seat),
            _ => false,
        };
    }

    /// <summary>How <paramref name="cards"/> would be played by this seat now, or null if not allowed.</summary>
    public TlCombo? CheckPlay(int seat, IReadOnlyList<int> cards) => CheckPlay(seat, cards, out _);

    /// <param name="reason">Why not: "3s" (the opening play must include 3♠), or null.</param>
    public TlCombo? CheckPlay(int seat, IReadOnlyList<int> cards, out string? reason)
    {
        reason = null;
        if (Phase != TlPhase.Playing || CurrentSeat != seat || cards.Count == 0) return null;
        if (cards.Distinct().Count() != cards.Count || !cards.All(Hands[seat].Contains)) return null;
        if (TlCombos.Read(cards) is not { } combo) return null;
        if (LastCombo is not null && !combo.Beats(LastCombo)) return null;
        if (MustPlayThreeOfSpades && !cards.Contains(TlCards.ThreeOfSpades)) { reason = "3s"; return null; }
        return combo;
    }

    /// <summary>Points for a play that gets chopped: a black 2 is 1, a red 2 is 2, a bomb is 3.</summary>
    public static int ChopValue(TlCombo beaten) =>
        beaten.IsBomb ? 3 : beaten.Cards.Where(TlCards.IsTwo).Sum(c => TlCards.IsRed(c) ? 2 : 1);

    bool DoPlay(int seat, IReadOnlyList<int> cards)
    {
        if (CheckPlay(seat, cards) is not { } combo) return false;
        if (LastCombo is { } beaten && combo.Chops(beaten))
        {
            int points = ChopValue(beaten);
            _chops.Add(new TlChop(seat, LastSeat, points, beaten, combo));
            _deltas[seat] += points;
            _deltas[LastSeat] -= points;
            _log.Add(new TlLogEntry(TlLogKind.Chop, seat, points, combo, LastSeat));
        }
        foreach (var c in cards) Hands[seat].Remove(c);
        Played.AddRange(cards);
        _played[seat] += cards.Count;
        MustPlayThreeOfSpades = false;
        if (LastCombo is null) Array.Clear(Trick);
        Trick[seat] = new TlTrickAction(false, combo);
        LastCombo = combo;
        LastSeat = seat;
        _log.Add(new TlLogEntry(TlLogKind.Play, seat, Combo: combo));

        if (Hands[seat].Count == 0)
        {
            _out.Add(seat);
            _log.Add(new TlLogEntry(TlLogKind.Out, seat, _out.Count));
            if (_out.Count == 1)
            {
                // Anyone who hasn't played a card yet is frozen out.
                for (int s = 0; s < Players; s++)
                    if (s != seat && _played[s] == 0)
                    {
                        _frozen[s] = true;
                        _log.Add(new TlLogEntry(TlLogKind.Frozen, s));
                    }
            }
            if (StillIn().Count() <= 1)
            {
                EndDeal(TlInstant.None, -1);
                PhaseVersion++;
                return true;
            }
        }
        AdvanceFrom(seat);
        PhaseVersion++;
        return true;
    }

    bool DoPass(int seat)
    {
        if (Phase != TlPhase.Playing || CurrentSeat != seat || LastCombo is null) return false;
        _passed[seat] = true;
        Trick[seat] = new TlTrickAction(true, null);
        _log.Add(new TlLogEntry(TlLogKind.Pass, seat));
        AdvanceFrom(seat);
        PhaseVersion++;
        return true;
    }

    IEnumerable<int> StillIn() => Enumerable.Range(0, Players).Where(s => !IsOut(s));

    /// <summary>The next player who may still act in this trick; when nobody can, the trick ends and the right player leads.</summary>
    void AdvanceFrom(int seat)
    {
        for (int k = 1; k < Players; k++)
        {
            int s = (seat + k) % Players;
            if (s == LastSeat) break;           // came round to whoever played last: everyone else passed
            if (!IsOut(s) && !_passed[s])
            {
                CurrentSeat = s;
                return;
            }
        }
        // Trick over: the last player to play leads, or if they're out, the next player still in.
        int leader = LastSeat;
        for (int k = 0; k < Players && IsOut(leader); k++) leader = NextSeat(leader);
        Array.Clear(_passed);
        LastCombo = null;
        CurrentSeat = leader;
    }

    /// <summary>Points a player left holding these cards pays: black 2 = 1, red 2 = 2, four of a kind = 3.</summary>
    public static int StuckValue(IReadOnlyList<int> hand, out List<int> counted)
    {
        counted = [];
        int points = 0;
        foreach (var c in hand.Where(TlCards.IsTwo)) { points += TlCards.IsRed(c) ? 2 : 1; counted.Add(c); }
        foreach (var quad in TlCombos.ByRank(hand).Where(kv => kv.Key != TlCards.RankTwo && kv.Value.Count == 4))
        {
            points += 3;
            counted.AddRange(quad.Value);
        }
        return points;
    }

    void EndDeal(TlInstant instant, int instantSeat)
    {
        var places = new List<int>();
        var placePoints = new int[Players];
        var stuck = new List<TlStuck>();
        if (instant != TlInstant.None)
        {
            places.Add(instantSeat);
            for (int k = 1; k < Players; k++) places.Add((instantSeat + k) % Players);
            for (int s = 0; s < Players; s++) placePoints[s] = s == instantSeat ? InstantWin * (Players - 1) : -InstantWin;
        }
        else
        {
            places.AddRange(_out);
            places.AddRange(StillIn());
            places.AddRange(Enumerable.Range(0, Players).Where(s => _frozen[s]));
            for (int i = 0; i < Players; i++) placePoints[places[i]] = PlaceScores[i];
            int winner = places[0];
            for (int s = 0; s < Players; s++)
            {
                if (_frozen[s])
                {
                    placePoints[s] -= FrozenPenalty;
                    placePoints[winner] += FrozenPenalty;
                }
                if (Hands[s].Count > 0 && StuckValue(Hands[s], out var counted) is int pts and > 0)
                {
                    stuck.Add(new TlStuck(s, pts, counted));
                    _deltas[s] -= pts;
                    _deltas[winner] += pts;
                }
            }
        }
        var changes = new int[Players];
        for (int s = 0; s < Players; s++)
        {
            changes[s] = placePoints[s] + _deltas[s];
            Scores[s] += changes[s];
        }
        bool over = DealNumber >= Settings.Deals;
        LastResult = new TlDealResult(places, instant, instantSeat, (bool[])_frozen.Clone(), _chops.ToList(), stuck,
            placePoints, changes, (int[])Scores.Clone(), Hands.Select(h => (IReadOnlyList<int>)h.ToList()).ToList(), over);
        _log.Add(new TlLogEntry(TlLogKind.DealOver, places[0], changes[places[0]]));
        if (over)
        {
            int best = Scores.Max();
            Winners = Enumerable.Range(0, Players).Where(s => Scores[s] == best).ToList();
        }
        Array.Clear(Ready);
        Phase = TlPhase.DealOver;
        CurrentSeat = -1;
        PhaseVersion++;
    }

    bool DoReady(int seat)
    {
        if (Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r))
        {
            if (LastResult is { MatchOver: true }) Phase = TlPhase.MatchOver;
            else StartDeal(LastResult!.Places[0]);
        }
        PhaseVersion++;
        return true;
    }

    /// <summary>What a player who ran out of time does: pass if they may, otherwise lead their lowest single.</summary>
    public TlAction AutoAction(int seat)
    {
        if (Phase == TlPhase.DealOver) return new TlAction(TlActionType.Ready);
        if (LastCombo is not null) return new TlAction(TlActionType.Pass);
        var hand = Hands[seat].OrderBy(TlCards.Power).ToList();
        return new TlAction(TlActionType.Play, [MustPlayThreeOfSpades ? TlCards.ThreeOfSpades : hand[0]]);
    }
}
