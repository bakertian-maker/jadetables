namespace GameWeb.Games.DouDizhu;

public enum DdzPhase { Bidding, Doubling, Playing, HandOver, MatchOver }

public enum DdzActionType { Bid, Pass, Double, Play, Ready }

/// <param name="Bid">For <see cref="DdzActionType.Bid"/>: 1, 2 or 3 points; always 1 to call or rob the landlord.</param>
/// <param name="Cards">For <see cref="DdzActionType.Play"/>: the cards played.</param>
public sealed record DdzAction(DdzActionType Type, int Bid = 0, IReadOnlyList<int>? Cards = null);

public sealed class DdzSettings
{
    /// <summary>Hands in a match.</summary>
    public int Hands { get; init; } = 6;
    /// <summary>Call and rob the landlord (叫地主 / 抢地主) instead of bidding 1–3 points.</summary>
    public bool Robbing { get; init; }
    /// <summary>Before the play, each player may double (加倍) what they win or lose.</summary>
    public bool Doubling { get; init; }
}

/// <summary>What one seat did in the current trick: played cards, or passed.</summary>
public sealed record TrickAction(bool Passed, DdzCombo? Combo);

/// <summary>How a hand ended.</summary>
/// <param name="Points">Bid × multiplier: what each farmer wins or loses, before any player's own doubling; the landlord wins or loses both farmers' points.</param>
public sealed record DdzResult(
    int Landlord, bool LandlordWon, int Bid, int Bombs, bool Spring, bool AntiSpring,
    int Multiplier, int Points, int[] Changes, IReadOnlyList<IReadOnlyList<int>> Hands)
{
    /// <summary>Times the landlord was robbed: each doubled the points (part of <see cref="Multiplier"/>).</summary>
    public int Robs { get; init; }
    /// <summary>Seats that doubled before the play.</summary>
    public IReadOnlyList<int> Doubled { get; init; } = [];
}

public enum DdzLogKind { Bid, Pass, Landlord, Redeal, Play, Win, Call, Rob, Double, NoDouble }

public sealed record DdzLogEntry(DdzLogKind Kind, int Seat, int Value = 0, DdzCombo? Combo = null);

/// <summary>
/// One Dou Dizhu match for three players: classic rules with 1–3 point bidding.
/// <list type="bullet">
/// <item>Each hand: 17 cards each, 3 left face down. Players bid once each in turn, 1, 2 or 3 points, each
/// bid higher than the last, or pass; 3 ends the bidding. The highest bidder is the landlord (地主), takes the
/// 3 cards and leads. If everyone passes, the cards are dealt again.</item>
/// <item>Play goes round: beat the last play with the same kind and length, play a bomb or the rocket, or
/// pass. After two passes in a row, whoever played last starts a new trick with anything.</item>
/// <item>The first to empty their hand wins for their side: the landlord alone, or the two farmers (农民).</item>
/// <item>Points = bid × 2 for each bomb or rocket played × 2 for a spring (the landlord won and neither farmer
/// played a card) or an anti-spring (the farmers won and the landlord played only once). Each farmer wins or
/// loses that much; the landlord twice as much.</item>
/// </list>
/// Two rules a room can choose:
/// <list type="bullet">
/// <item><see cref="DdzSettings.Robbing"/>: instead of bidding points, players in turn may call the landlord (叫地主),
/// which is worth 1 point. After a call, each player who hasn't been asked yet may rob it (抢地主); if anyone did, the
/// caller may rob it back once. Each rob doubles the points, and the last to call or rob is the landlord. A player
/// who declined to call can't rob.</item>
/// <item><see cref="DdzSettings.Doubling"/>: once the landlord has the three cards, the farmers and then the landlord
/// may each double (加倍). A farmer's double counts between that farmer and the landlord, the landlord's against both.</item>
/// </list>
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class DdzGame
{
    public const int Players = 3;
    public const int HandSize = 17;

    readonly Random _rng;
    readonly List<DdzLogEntry> _log = [];
    int _firstBidder;
    int _landlordPlays;
    int _farmerPlays;
    int _passesInRow;
    /// <summary>Who called the landlord (robbing only); the landlord unless someone robs.</summary>
    int _caller = -1;

    public DdzGame(DdzSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        for (int s = 0; s < Players; s++) Hands[s] = [];
    }

    public DdzSettings Settings { get; }
    public DdzPhase Phase { get; private set; }
    /// <summary>1-based number of the hand being played.</summary>
    public int HandNumber { get; private set; }
    public List<int>[] Hands { get; } = new List<int>[Players];
    /// <summary>The three cards for the landlord; shown to everyone once the bidding is over.</summary>
    public List<int> Bottom { get; private set; } = [];
    public int Landlord { get; private set; } = -1;
    /// <summary>The highest bid so far (0 = none yet).</summary>
    public int Bid { get; private set; }
    /// <summary>
    /// Each seat's bid this hand: null = not yet asked, 0 = passed, 1–3 = points. With robbing: 1 = called,
    /// <see cref="RobBid"/> = robbed, <see cref="NoRobBid"/> = asked to rob but passed.
    /// </summary>
    public int?[] Bids { get; } = new int?[Players];
    public const int RobBid = 2, NoRobBid = -1;
    /// <summary>Times the landlord has been robbed this hand.</summary>
    public int Robs { get; private set; }
    /// <summary>Whether each seat doubled: null = not asked yet, or the rule is off.</summary>
    public bool?[] Doubled { get; } = new bool?[Players];
    public int CurrentSeat { get; private set; }
    /// <summary>The play to beat, and who made it; null when a new trick starts.</summary>
    public DdzCombo? LastCombo { get; private set; }
    public int LastSeat { get; private set; } = -1;
    /// <summary>What each seat did in the current trick, for display.</summary>
    public TrickAction?[] Trick { get; } = new TrickAction?[Players];
    /// <summary>Every card played so far this hand (for the card counter).</summary>
    public List<int> Played { get; } = [];
    /// <summary>Bombs and rockets played this hand.</summary>
    public int Bombs { get; private set; }
    public int[] Scores { get; } = new int[Players];
    public bool[] Ready { get; } = new bool[Players];
    public DdzResult? LastResult { get; private set; }
    public IReadOnlyList<DdzLogEntry> Log => _log;
    /// <summary>Changes whenever whose turn it is, or the phase, changes (the room times turns by it).</summary>
    public int PhaseVersion { get; private set; }
    /// <summary>The current multiplier: 2 for each rob, bomb or rocket so far. Players' own doubling is not in it.</summary>
    public int Multiplier => 1 << (Bombs + Robs);

    public bool IsLeading(int seat) => Phase == DdzPhase.Playing && CurrentSeat == seat && LastCombo is null;

    public void StartMatch()
    {
        HandNumber = 1;
        _firstBidder = _rng.Next(Players);
        Deal();
    }

    /// <summary>Times the cards have been dealt, counting hands dealt again because nobody bid.</summary>
    public int DealCount { get; private set; }

    void Deal()
    {
        DealCount++;
        var deck = Cards.ShuffledDeck(_rng);
        for (int s = 0; s < Players; s++) Hands[s] = Cards.SortForDisplay(deck.Skip(s * HandSize).Take(HandSize));
        Bottom = Cards.SortForDisplay(deck.Skip(Players * HandSize));
        Landlord = -1;
        Bid = 0;
        Array.Clear(Bids);
        Array.Clear(Doubled);
        Robs = 0;
        _caller = -1;
        Array.Clear(Trick);
        Array.Clear(Ready);
        LastCombo = null;
        LastSeat = -1;
        Played.Clear();
        Bombs = 0;
        _landlordPlays = _farmerPlays = _passesInRow = 0;
        CurrentSeat = _firstBidder;
        Phase = DdzPhase.Bidding;
        PhaseVersion++;
    }

    public bool Apply(int seat, DdzAction action)
    {
        if (seat is < 0 or >= Players) return false;
        return (Phase, action.Type) switch
        {
            (DdzPhase.Bidding, DdzActionType.Bid) => DoBid(seat, action.Bid),
            (DdzPhase.Bidding, DdzActionType.Pass) => DoBid(seat, 0),
            (DdzPhase.Doubling, DdzActionType.Double) => DoDouble(seat, true),
            (DdzPhase.Doubling, DdzActionType.Pass) => DoDouble(seat, false),
            (DdzPhase.Playing, DdzActionType.Play) => DoPlay(seat, action.Cards ?? []),
            (DdzPhase.Playing, DdzActionType.Pass) => DoPass(seat),
            (DdzPhase.HandOver, DdzActionType.Ready) => DoReady(seat),
            _ => false,
        };
    }

    // ---------------------------------------------------------------- bidding

    /// <summary>Bids this seat may make now: higher than the current bid, or 1 to call or rob.</summary>
    public IEnumerable<int> AllowedBids(int seat) =>
        Phase != DdzPhase.Bidding || CurrentSeat != seat ? [] : Settings.Robbing ? [1] : Enumerable.Range(Bid + 1, 3 - Bid);

    bool DoBid(int seat, int points)
    {
        if (Settings.Robbing) return DoCall(seat, points);
        if (CurrentSeat != seat || Bids[seat] is not null) return false;
        if (points != 0 && (points <= Bid || points > 3)) return false;
        Bids[seat] = points;
        if (points > 0)
        {
            Bid = points;
            _log.Add(new DdzLogEntry(DdzLogKind.Bid, seat, points));
        }
        else _log.Add(new DdzLogEntry(DdzLogKind.Pass, seat));

        if (points == 3 || Bids.All(b => b is not null))
        {
            if (Bid == 0) return Redeal();
            BecomeLandlord(Array.FindIndex(Bids, b => b == Bid));
        }
        else CurrentSeat = (CurrentSeat + 1) % Players;
        PhaseVersion++;
        return true;
    }

    /// <summary>Nobody wanted it: deal again, starting with the next player.</summary>
    bool Redeal()
    {
        _log.Add(new DdzLogEntry(DdzLogKind.Redeal, -1));
        _firstBidder = (_firstBidder + 1) % Players;
        Deal();
        return true;
    }

    void BecomeLandlord(int seat)
    {
        Landlord = seat;
        Hands[seat] = Cards.SortForDisplay(Hands[seat].Concat(Bottom));
        _log.Add(new DdzLogEntry(DdzLogKind.Landlord, seat, Bid * Multiplier));
        Phase = Settings.Doubling ? DdzPhase.Doubling : DdzPhase.Playing;
        CurrentSeat = Settings.Doubling ? (seat + 1) % Players : seat;
    }

    /// <summary>Calling and robbing (叫地主 / 抢地主). <see cref="LastSeat"/> is whoever called or robbed last.</summary>
    bool DoCall(int seat, int points)
    {
        if (CurrentSeat != seat || points is not (0 or 1)) return false;
        bool called = Bid > 0;
        if (points == 1)
        {
            if (called) Robs++;
            else
            {
                Bid = 1;
                _caller = seat;
            }
            Bids[seat] = called ? RobBid : 1;
            LastSeat = seat;
            _log.Add(new DdzLogEntry(called ? DdzLogKind.Rob : DdzLogKind.Call, seat));
        }
        else
        {
            if (seat != _caller) Bids[seat] = called ? NoRobBid : 0;
            _log.Add(new DdzLogEntry(DdzLogKind.Pass, seat));
        }

        int next = (seat + 1) % Players;
        if (Bids.Any(b => b is null)) CurrentSeat = next;                      // everyone is asked once, in turn
        else if (Bid == 0) return Redeal();
        else if (LastSeat != _caller && seat != _caller) CurrentSeat = _caller;   // robbed: the caller may rob it back
        else
        {
            BecomeLandlord(LastSeat);
            LastSeat = -1;
        }
        PhaseVersion++;
        return true;
    }

    bool DoDouble(int seat, bool yes)
    {
        if (CurrentSeat != seat) return false;
        Doubled[seat] = yes;
        _log.Add(new DdzLogEntry(yes ? DdzLogKind.Double : DdzLogKind.NoDouble, seat));
        if (seat == Landlord) Phase = DdzPhase.Playing;   // the landlord decides last, and then leads
        else CurrentSeat = (seat + 1) % Players;
        PhaseVersion++;
        return true;
    }

    // ---------------------------------------------------------------- play

    /// <summary>How <paramref name="cards"/> would be played by this seat now, or null if it isn't allowed.</summary>
    public DdzCombo? CheckPlay(int seat, IReadOnlyList<int> cards)
    {
        if (Phase != DdzPhase.Playing || CurrentSeat != seat || cards.Count == 0) return null;
        if (cards.Distinct().Count() != cards.Count || !cards.All(Hands[seat].Contains)) return null;
        return Combos.Read(cards, LastCombo);
    }

    bool DoPlay(int seat, IReadOnlyList<int> cards)
    {
        if (CheckPlay(seat, cards) is not { } combo) return false;
        foreach (var c in cards) Hands[seat].Remove(c);
        Played.AddRange(cards);
        if (combo.IsBomb) Bombs++;
        if (seat == Landlord) _landlordPlays++; else _farmerPlays++;
        if (LastCombo is null) Array.Clear(Trick);   // a new trick: clear the previous one from view
        Trick[seat] = new TrickAction(false, combo);
        LastCombo = combo;
        LastSeat = seat;
        _passesInRow = 0;
        _log.Add(new DdzLogEntry(DdzLogKind.Play, seat, Combo: combo));

        if (Hands[seat].Count == 0) FinishHand(seat);
        else CurrentSeat = (seat + 1) % Players;
        PhaseVersion++;
        return true;
    }

    bool DoPass(int seat)
    {
        if (Phase != DdzPhase.Playing || CurrentSeat != seat || LastCombo is null) return false;   // the leader must play
        Trick[seat] = new TrickAction(true, null);
        _log.Add(new DdzLogEntry(DdzLogKind.Pass, seat));
        if (++_passesInRow == 2)
        {
            // Both others passed: the last player starts a new trick.
            CurrentSeat = LastSeat;
            LastCombo = null;
            _passesInRow = 0;
        }
        else CurrentSeat = (seat + 1) % Players;
        PhaseVersion++;
        return true;
    }

    /// <summary>What a player who ran out of time does: pass if they can, otherwise lead their lowest card.</summary>
    public DdzAction AutoAction(int seat)
    {
        if (Phase is DdzPhase.Bidding or DdzPhase.Doubling) return new DdzAction(DdzActionType.Pass);
        if (Phase == DdzPhase.HandOver) return new DdzAction(DdzActionType.Ready);
        if (LastCombo is not null) return new DdzAction(DdzActionType.Pass);
        var lowest = Hands[seat].OrderBy(Cards.Rank).First();
        return new DdzAction(DdzActionType.Play, Cards: [lowest]);
    }

    void FinishHand(int winner)
    {
        bool landlordWon = winner == Landlord;
        bool spring = landlordWon && _farmerPlays == 0;
        bool antiSpring = !landlordWon && _landlordPlays == 1;
        int multiplier = Multiplier * (spring || antiSpring ? 2 : 1);
        int points = Bid * multiplier;
        var changes = new int[Players];
        for (int s = 0; s < Players; s++)
        {
            if (s == Landlord) continue;
            int stake = points * (Doubled[s] == true ? 2 : 1) * (Doubled[Landlord] == true ? 2 : 1);
            changes[s] = landlordWon ? -stake : stake;
            changes[Landlord] -= changes[s];
        }
        for (int s = 0; s < Players; s++) Scores[s] += changes[s];
        LastResult = new DdzResult(Landlord, landlordWon, Bid, Bombs, spring, antiSpring, multiplier, points, changes,
            Hands.Select(h => (IReadOnlyList<int>)h.ToList()).ToList())
        {
            Robs = Robs,
            Doubled = Enumerable.Range(0, Players).Where(s => Doubled[s] == true).ToList(),
        };
        _log.Add(new DdzLogEntry(DdzLogKind.Win, winner, landlordWon ? 1 : 0));
        Array.Clear(Ready);
        Phase = DdzPhase.HandOver;
    }

    bool DoReady(int seat)
    {
        if (Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r))
        {
            if (HandNumber >= Settings.Hands)
            {
                Phase = DdzPhase.MatchOver;
            }
            else
            {
                HandNumber++;
                _firstBidder = (_firstBidder + 1) % Players;
                Deal();
            }
        }
        PhaseVersion++;
        return true;
    }

    /// <summary>
    /// A copy of the hand in play as <paramref name="viewer"/> might imagine it, for the computer's look-ahead:
    /// the viewer's own cards as they are, and the cards it can't see dealt at random between the other two
    /// (each keeps their number of cards; the landlord keeps any of the face-up bottom cards not yet played).
    /// </summary>
    internal DdzGame Imagine(int viewer, Random rng)
    {
        var copy = new DdzGame(Settings, rng)
        {
            Phase = Phase, HandNumber = HandNumber, Bottom = Bottom, Landlord = Landlord, Bid = Bid,
            CurrentSeat = CurrentSeat, LastCombo = LastCombo, LastSeat = LastSeat, Bombs = Bombs, Robs = Robs,
            _firstBidder = _firstBidder, _landlordPlays = _landlordPlays, _farmerPlays = _farmerPlays, _passesInRow = _passesInRow,
        };
        copy.Played.AddRange(Played);
        Doubled.CopyTo(copy.Doubled, 0);
        var seen = new HashSet<int>(Hands[viewer]);
        seen.UnionWith(Played);
        var landlordKnown = Landlord >= 0 && Landlord != viewer ? Bottom.Where(c => !seen.Contains(c)).ToList() : [];
        seen.UnionWith(landlordKnown);
        var hidden = Enumerable.Range(0, Cards.Count).Where(c => !seen.Contains(c)).ToList();
        for (int i = hidden.Count - 1; i > 0; i--)
        {
            int j = rng.Next(i + 1);
            (hidden[i], hidden[j]) = (hidden[j], hidden[i]);
        }
        int next = 0;
        for (int s = 0; s < Players; s++)
        {
            if (s == viewer) { copy.Hands[s] = [.. Hands[s]]; continue; }
            var hand = s == Landlord ? new List<int>(landlordKnown) : [];
            while (hand.Count < Hands[s].Count) hand.Add(hidden[next++]);
            copy.Hands[s] = hand;
        }
        return copy;
    }

    /// <summary>True if the two seats are on the same side this hand (both farmers).</summary>
    public bool SameSide(int a, int b) => a == b || (Landlord >= 0 && a != Landlord && b != Landlord);
}
