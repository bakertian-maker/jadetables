namespace GameWeb.Games.Tractor;

public enum TrPhase { Bidding, Burying, Playing, DealOver, MatchOver }

public enum TrActionType { Declare, Pass, Bury, Play, Ready }

/// <param name="Cards">Declare: the level card(s) or joker pair shown. Bury: the 8 cards. Play: the cards.</param>
public sealed record TrAction(TrActionType Type, IReadOnlyList<int>? Cards = null);

public sealed class TrSettings
{
    /// <summary>The match ends when a team's level goes past this one (14 = past A, the full game).</summary>
    public int TargetLevel { get; init; } = 14;
    /// <summary>A safety cap so a match always ends.</summary>
    public int MaxDeals { get; init; } = 60;
}

/// <summary>A trump declaration: who, which suit (−1 no-trump), and how strong (1 one level card, 2 a pair, 3 two small jokers, 4 two big jokers).</summary>
public sealed record TrDeclaration(int Seat, int Suit, int Strength, IReadOnlyList<int> Cards);

/// <summary>How a deal ended.</summary>
/// <param name="DefenderPoints">Points the defenders took, kitty bonus included.</param>
/// <param name="KittyBonus">Points added from the kitty (when the defenders won the last trick).</param>
/// <param name="LevelUps">Levels gained by the team that went up (0 if none).</param>
public sealed record TrDealResult(
    int Dealer, int DeclarerTeam, TrTrump Trump, int DefenderPoints, int KittyBonus, int KittyMultiplier,
    IReadOnlyList<int> Kitty, int UpTeam, int LevelUps, int[] LevelsAfter, int NextDealer, int? MatchWinner);

public enum TrLogKind { DealStart, Declare, NoDeclare, Bury, Play, ThrowFailed, TrickWon, DealOver }

public sealed record TrLogEntry(TrLogKind Kind, int Seat, int Value = 0, IReadOnlyList<int>? Cards = null, int Suit = -9);

/// <summary>What one seat played in the current trick.</summary>
public sealed record TrTrickPlay(int Seat, IReadOnlyList<int> Cards);

/// <summary>
/// One match of Tractor (拖拉机, also called 升级 or 80 Points) for four players in two teams, partners
/// sitting opposite (seats 0 + 2 and 1 + 3). Two packs with jokers, 25 cards each and 8 in the kitty.
/// <list type="bullet">
/// <item>Each team has a level, starting at 2. The dealer's team are the declarers; their level is this
/// deal's trump rank.</item>
/// <item>After the deal, players may declare the trump suit by showing a card of the trump rank, or
/// overcall with a pair of them, or a pair of jokers for no-trump. If nobody declares, the kitty's first
/// suit card decides. In the first deal, whoever declares becomes the dealer.</item>
/// <item>The dealer takes the kitty and buries 8 cards, then leads. Players must follow the led suit
/// (all trumps count as one suit), match pairs and tractors where they can, and the highest play of the
/// led shape wins; trumps beat other suits. A lead of several top units at once ("throw", 甩牌) is
/// allowed only if no one can beat any part of it; otherwise only its smallest beatable part is played.</item>
/// <item>The defenders collect points (5s, 10s, Ks; 200 in all). If they win the last trick, the kitty's
/// points count too, multiplied. Their total decides who goes up: under 80 the declarers go up (3 levels
/// at 0, 2 under 40, 1 under 80); 80 or more and the defenders take over, going up 1 at 120, 2 at 160, 3 at 200.</item>
/// </list>
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class TrGame
{
    public const int Players = 4;
    public const int HandSize = 25;
    public const int KittySize = 8;

    readonly Random _rng;
    readonly List<TrLogEntry> _log = [];
    readonly List<TrTrickPlay> _trick = [];
    readonly List<int> _kitty = [];
    readonly bool[] _passedSinceDeclare = new bool[Players];
    bool _firstDeal = true;
    int _bidTurns;

    public TrGame(TrSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        for (int s = 0; s < Players; s++) Hands[s] = [];
    }

    public TrSettings Settings { get; }
    public TrPhase Phase { get; private set; }
    public int DealNumber { get; private set; }
    /// <summary>Levels of team 0 (seats 0, 2) and team 1 (seats 1, 3).</summary>
    public int[] Levels { get; } = [2, 2];
    /// <summary>The dealer, or −1 in the first deal until someone declares.</summary>
    public int Dealer { get; private set; } = -1;
    public int DeclarerTeam => Dealer < 0 ? -1 : TeamOf(Dealer);
    public int TrumpLevel => Dealer < 0 ? Levels[0] : Levels[TeamOf(Dealer)];
    public TrDeclaration? Declaration { get; private set; }
    public TrTrump Trump { get; private set; } = new(2, -1);
    public List<int>[] Hands { get; } = new List<int>[Players];
    public int CurrentSeat { get; private set; }
    public IReadOnlyList<TrTrickPlay> CurrentTrick => _trick;
    public IReadOnlyList<TrTrickPlay> LastTrick { get; private set; } = [];
    public int LastTrickWinner { get; private set; } = -1;
    public int TrickNumber { get; private set; }
    public int DefenderPoints { get; private set; }
    /// <summary>The cards the dealer buried (shown to the dealer; to everyone at the end).</summary>
    public IReadOnlyList<int> Kitty => _kitty;
    public List<int> Played { get; } = [];
    public bool[] Ready { get; } = new bool[Players];
    public TrDealResult? LastResult { get; private set; }
    public int? Winner { get; private set; }
    public IReadOnlyList<TrLogEntry> Log => _log;
    public int PhaseVersion { get; private set; }

    public static int TeamOf(int seat) => seat % 2;
    public static int PartnerOf(int seat) => (seat + 2) % 4;
    public static int NextSeat(int seat) => (seat + 1) % Players;

    public void StartMatch()
    {
        DealNumber = 0;
        Levels[0] = Levels[1] = 2;
        Dealer = -1;
        _firstDeal = true;
        Winner = null;
        LastResult = null;
        StartDeal();
    }

    void ResetDeal()
    {
        _trick.Clear();
        _kitty.Clear();
        Played.Clear();
        Array.Clear(Ready);
        Array.Clear(_passedSinceDeclare);
        LastTrick = [];
        LastTrickWinner = -1;
        TrickNumber = 0;
        DefenderPoints = 0;
        Declaration = null;
        _bidTurns = 0;
    }

    void StartDeal()
    {
        DealNumber++;
        ResetDeal();
        var pack = TrCards.ShuffledPack(_rng);
        for (int s = 0; s < Players; s++) Hands[s] = pack.Skip(s * HandSize).Take(HandSize).ToList();
        _kitty.AddRange(pack.Skip(Players * HandSize));
        BeginBidding();
    }

    /// <summary>Test hook: fixed hands and kitty; dealer −1 means the first deal (whoever declares deals).</summary>
    internal void StartWithHands(List<int>[] hands, List<int> kitty, int dealer = -1, int[]? levels = null)
    {
        DealNumber++;
        ResetDeal();
        if (levels is not null) { Levels[0] = levels[0]; Levels[1] = levels[1]; }
        Dealer = dealer;
        _firstDeal = dealer < 0;
        for (int s = 0; s < Players; s++) Hands[s] = hands[s].ToList();
        _kitty.AddRange(kitty);
        BeginBidding();
    }

    void BeginBidding()
    {
        Trump = new TrTrump(TrumpLevel, -1);
        SortHands();
        Phase = TrPhase.Bidding;
        CurrentSeat = Dealer >= 0 ? Dealer : 0;
        _log.Add(new TrLogEntry(TrLogKind.DealStart, Dealer, DealNumber));
        PhaseVersion++;
    }

    void SortHands()
    {
        for (int s = 0; s < Players; s++) Hands[s] = Trump.SortForDisplay(Hands[s]);
    }

    public bool Apply(int seat, TrAction action)
    {
        if (seat is < 0 or >= Players) return false;
        return (Phase, action.Type) switch
        {
            (TrPhase.Bidding, TrActionType.Declare) => DoDeclare(seat, action.Cards ?? []),
            (TrPhase.Bidding, TrActionType.Pass) => DoBidPass(seat),
            (TrPhase.Burying, TrActionType.Bury) => DoBury(seat, action.Cards ?? []),
            (TrPhase.Playing, TrActionType.Play) => DoPlay(seat, action.Cards ?? []),
            (TrPhase.DealOver, TrActionType.Ready) => DoReady(seat),
            _ => false,
        };
    }

    // ------------------------------------------------------------------ bidding

    /// <summary>Reads cards shown to declare: one or two of the trump rank in one suit, or two identical jokers.</summary>
    public TrDeclaration? ReadDeclaration(int seat, IReadOnlyList<int> cards)
    {
        if (cards.Count is < 1 or > 2 || !cards.All(Hands[seat].Contains) || cards.Distinct().Count() != cards.Count) return null;
        if (cards.Count == 2 && TrCards.Face(cards[0]) != TrCards.Face(cards[1])) return null;
        int v = TrCards.Value(cards[0]);
        if (v >= TrCards.SmallJoker)
            return cards.Count == 2 ? new TrDeclaration(seat, -1, v == TrCards.BigJoker ? 4 : 3, cards.ToList()) : null;
        if (v != TrumpLevel) return null;
        return new TrDeclaration(seat, TrCards.Suit(cards[0]), cards.Count, cards.ToList());
    }

    /// <summary>The declarations this seat could make now: each beats the current one.</summary>
    public List<TrDeclaration> DeclareOptions(int seat)
    {
        var list = new List<TrDeclaration>();
        if (Phase != TrPhase.Bidding) return list;
        foreach (var g in Hands[seat].GroupBy(TrCards.Face))
        {
            var cards = g.ToList();
            if (ReadDeclaration(seat, [cards[0]]) is { } one && Beats(one)) list.Add(one);
            if (cards.Count == 2 && ReadDeclaration(seat, cards) is { } two && Beats(two)) list.Add(two);
        }
        return list;
    }

    bool Beats(TrDeclaration d) => Declaration is null || d.Strength > Declaration.Strength;

    bool DoDeclare(int seat, IReadOnlyList<int> cards)
    {
        if (CurrentSeat != seat || ReadDeclaration(seat, cards) is not { } d || !Beats(d)) return false;
        Declaration = d;
        Array.Clear(_passedSinceDeclare);
        _log.Add(new TrLogEntry(TrLogKind.Declare, seat, d.Strength, d.Cards, d.Suit));
        _bidTurns++;
        CurrentSeat = NextSeat(seat);
        PhaseVersion++;
        return true;
    }

    bool DoBidPass(int seat)
    {
        if (CurrentSeat != seat) return false;
        _passedSinceDeclare[seat] = true;
        _bidTurns++;
        // Bidding ends once everyone has had a turn and the other three have passed since the last declaration.
        bool done = Declaration is not null
            ? Enumerable.Range(0, Players).Where(s => s != Declaration.Seat).All(s => _passedSinceDeclare[s])
            : _bidTurns >= Players;
        if (done) EndBidding();
        else CurrentSeat = NextSeat(seat);
        PhaseVersion++;
        return true;
    }

    void EndBidding()
    {
        int suit;
        if (Declaration is { } d)
        {
            suit = d.Suit;
            if (_firstDeal) Dealer = d.Seat;
        }
        else
        {
            // Nobody declared: the first suit card of the kitty names trumps (all jokers: no-trump).
            suit = _kitty.Where(c => !TrCards.IsJoker(c)).Select(TrCards.Suit).DefaultIfEmpty(-1).First();
            if (_firstDeal) Dealer = 0;
            _log.Add(new TrLogEntry(TrLogKind.NoDeclare, Dealer, Suit: suit));
        }
        _firstDeal = false;
        Trump = new TrTrump(TrumpLevel, suit);
        // The dealer picks up the kitty.
        Hands[Dealer].AddRange(_kitty);
        _kitty.Clear();
        SortHands();
        Phase = TrPhase.Burying;
        CurrentSeat = Dealer;
    }

    // ------------------------------------------------------------------ burying

    bool DoBury(int seat, IReadOnlyList<int> cards)
    {
        if (seat != Dealer || cards.Count != KittySize || cards.Distinct().Count() != KittySize || !cards.All(Hands[seat].Contains)) return false;
        foreach (var c in cards) Hands[seat].Remove(c);
        _kitty.AddRange(cards);
        _log.Add(new TrLogEntry(TrLogKind.Bury, seat));
        Phase = TrPhase.Playing;
        CurrentSeat = Dealer;
        PhaseVersion++;
        return true;
    }

    // ------------------------------------------------------------------ playing

    public bool IsLeading(int seat) => Phase == TrPhase.Playing && CurrentSeat == seat && _trick.Count == 0;

    /// <summary>
    /// Checks a play. For a lead of several units, <paramref name="actual"/> is what really gets played:
    /// the whole throw if nobody can beat any part of it, otherwise its smallest beatable unit.
    /// </summary>
    public bool CheckPlay(int seat, IReadOnlyList<int> cards, out IReadOnlyList<int> actual)
    {
        actual = cards;
        if (Phase != TrPhase.Playing || CurrentSeat != seat || cards.Count == 0) return false;
        if (cards.Distinct().Count() != cards.Count || !cards.All(Hands[seat].Contains)) return false;
        if (_trick.Count == 0)
        {
            var shape = TrPlays.Shape(cards, Trump);
            if (shape is null) return false;
            if (!shape.IsSingleUnit)
            {
                int group = Trump.Group(cards[0]);
                var beatable = shape.Units
                    .Where(u => Enumerable.Range(0, Players).Any(s => s != seat && TrPlays.CanBeat(Hands[s], u, group, Trump)))
                    .OrderBy(u => u.Kind == TrUnitKind.Single ? 0 : u.Kind == TrUnitKind.Pair ? 1 : 2).ThenBy(u => u.TopOrder)
                    .ToList();
                if (beatable.Count > 0) actual = beatable[0].Cards;
            }
            return true;
        }
        return TrPlays.IsLegalFollow(Hands[seat], cards, _trick[0].Cards, Trump);
    }

    public bool CheckPlay(int seat, IReadOnlyList<int> cards) => CheckPlay(seat, cards, out _);

    /// <summary>Who is winning the current trick so far.</summary>
    public int TrickLeader()
    {
        if (_trick.Count == 0) return -1;
        var best = _trick[0];
        foreach (var p in _trick.Skip(1))
            if (TrPlays.Beats(p.Cards, best.Cards, _trick[0].Cards, Trump)) best = p;
        return best.Seat;
    }

    bool DoPlay(int seat, IReadOnlyList<int> cards)
    {
        if (!CheckPlay(seat, cards, out var actual)) return false;
        if (actual.Count != cards.Count)
            _log.Add(new TrLogEntry(TrLogKind.ThrowFailed, seat, Cards: cards.ToList()));
        foreach (var c in actual) Hands[seat].Remove(c);
        Played.AddRange(actual);
        _trick.Add(new TrTrickPlay(seat, actual.ToList()));
        _log.Add(new TrLogEntry(TrLogKind.Play, seat, Cards: actual.ToList()));
        if (_trick.Count < Players)
        {
            CurrentSeat = NextSeat(seat);
            PhaseVersion++;
            return true;
        }
        // Trick complete.
        int winner = TrickLeader();
        int points = _trick.Sum(p => TrCards.Points(p.Cards));
        if (TeamOf(winner) != DeclarerTeam) DefenderPoints += points;
        _log.Add(new TrLogEntry(TrLogKind.TrickWon, winner, points));
        LastTrick = _trick.ToList();
        LastTrickWinner = winner;
        TrickNumber++;
        var lead = _trick[0].Cards;
        _trick.Clear();
        if (Hands.All(h => h.Count == 0)) EndDeal(winner, lead);
        else CurrentSeat = winner;
        PhaseVersion++;
        return true;
    }

    /// <summary>How many levels a team goes up, and who, for the defenders' points.</summary>
    public static (bool DefendersWin, int Levels) Outcome(int defenderPoints) => defenderPoints switch
    {
        0 => (false, 3),
        < 40 => (false, 2),
        < 80 => (false, 1),
        < 120 => (true, 0),
        < 160 => (true, 1),
        < 200 => (true, 2),
        _ => (true, 3),
    };

    void EndDeal(int lastWinner, IReadOnlyList<int> lastLead)
    {
        int bonus = 0, multiplier = 0;
        if (TeamOf(lastWinner) != DeclarerTeam)
        {
            // The defenders took the last trick: the kitty's points, doubled for a single, ×4 for a pair, ×8 for more.
            var shape = TrPlays.Shape(lastLead, Trump)!;
            int biggest = shape.Units.Max(u => u.Size);
            multiplier = biggest == 1 ? 2 : biggest == 2 ? 4 : 8;
            bonus = TrCards.Points(_kitty) * multiplier;
            DefenderPoints += bonus;
        }
        var (defendersWin, ups) = Outcome(DefenderPoints);
        int declarers = DeclarerTeam, defenders = 1 - declarers;
        int upTeam = defendersWin ? defenders : declarers;
        if (ups > 0) Levels[upTeam] += ups;
        int nextDealer = defendersWin ? NextSeat(Dealer) : PartnerOf(Dealer);
        int? matchWinner = Levels[upTeam] > Settings.TargetLevel ? upTeam : null;
        if (matchWinner is null && DealNumber >= Settings.MaxDeals) matchWinner = Levels[0] >= Levels[1] ? 0 : 1;
        // Levels shown and played stop at A.
        for (int t = 0; t < 2; t++) Levels[t] = Math.Min(Levels[t], 14);
        LastResult = new TrDealResult(Dealer, declarers, Trump, DefenderPoints, bonus, multiplier, _kitty.ToList(),
            upTeam, ups, (int[])Levels.Clone(), nextDealer, matchWinner);
        _log.Add(new TrLogEntry(TrLogKind.DealOver, Dealer, DefenderPoints));
        Winner = matchWinner;
        Dealer = nextDealer;
        Array.Clear(Ready);
        Phase = TrPhase.DealOver;
        CurrentSeat = -1;
    }

    bool DoReady(int seat)
    {
        if (Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r))
        {
            if (Winner is not null) Phase = TrPhase.MatchOver;
            else StartDeal();
        }
        PhaseVersion++;
        return true;
    }

    // ------------------------------------------------------------------ helpers for the room and players

    /// <summary>What a player who ran out of time does: pass the bidding, bury their lowest cards, play the lowest legal cards.</summary>
    public TrAction AutoAction(int seat) => Phase switch
    {
        TrPhase.Bidding => new TrAction(TrActionType.Pass),
        TrPhase.Burying => new TrAction(TrActionType.Bury, TrBot.ChooseBury(this, seat, TrLevel.Beginner)),
        TrPhase.DealOver => new TrAction(TrActionType.Ready),
        _ => new TrAction(TrActionType.Play, TrBot.LowestPlay(this, seat)),
    };
}
