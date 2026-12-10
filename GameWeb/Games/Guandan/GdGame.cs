namespace GameWeb.Games.Guandan;

public enum GdPhase { Tribute, Playing, RoundOver, MatchOver }

public enum GdActionType { Play, Pass, ReturnTribute, Ready }

/// <param name="Cards">For Play: the cards played. For ReturnTribute: the one card returned.</param>
public sealed record GdAction(GdActionType Type, IReadOnlyList<int>? Cards = null);

public sealed class GdSettings
{
    /// <summary>The level a team must win at to take the match: 14 (A) for a full game, lower for a shorter one.</summary>
    public int TargetLevel { get; init; } = 14;
    /// <summary>A safety cap so a match always ends.</summary>
    public int MaxRounds { get; init; } = 60;
}

/// <summary>What one seat did in the current trick: played cards, or passed.</summary>
public sealed record GdTrickAction(bool Passed, GdCombo? Combo);

/// <summary>A tribute card given at the start of a round, and the card given back.</summary>
public sealed record GdTribute(int From, int To, int Card, int? Returned);

/// <summary>How a round ended.</summary>
/// <param name="Order">Seats in finishing order (头游 first); players still holding cards are listed last.</param>
/// <param name="Gain">Levels the winning team went up: 3, 2 or 1.</param>
public sealed record GdRoundResult(
    IReadOnlyList<int> Order, int WinningTeam, int Gain, int LevelPlayed, int[] LevelsBefore, int[] LevelsAfter,
    bool MatchWon, IReadOnlyList<IReadOnlyList<int>> Hands);

public enum GdLogKind { RoundStart, Tribute, AntiTribute, Return, Play, Pass, Out, PartnerLead, RoundWon }

public sealed record GdLogEntry(GdLogKind Kind, int Seat, int Other = -1, int Value = 0, GdCombo? Combo = null, int Card = -1);

/// <summary>
/// One Guandan (掼蛋) match for four players in two teams: seats 0 and 2 against 1 and 3, partners
/// sitting opposite. Tournament rules:
/// <list type="bullet">
/// <item>Two packs, 27 cards each. Each team has a level, starting at 2; a round is played at the
/// level of the team that won the last one. That level's cards rank just under the jokers, and its
/// two hearts are wild: they stand for any card except a joker.</item>
/// <item>Plays: single, pair, triple, full house (three and a pair), straight (exactly five), tube
/// (three pairs in a row), plate (two triples in a row), and bombs: four or more of a kind, the
/// straight flush (between five and six of a kind), and the four jokers (highest).</item>
/// <item>Beat the last play with the same kind and size, or a bomb; or pass. When everyone else has
/// passed, the last player leads again; if they have gone out, their partner leads (接风).</item>
/// <item>The round ends when both players of one team are out. The first out (头游) wins for their
/// team, which goes up 3 levels if the partner was second, 2 if third and 1 if last.</item>
/// <item>Next round, the losing team's lower finisher gives their highest card (not a wild heart) to the winner, who
/// gives back any card of 10 or lower. If both losers were last (双下) both pay, the bigger card going
/// to the winner. Holding both big jokers between the payers cancels the tribute (抗贡). The payer
/// of the bigger tribute leads; with no tribute, the winner leads.</item>
/// <item>A team at the target level (A in a full game) that wins a round at its own level, with the
/// partner not last, wins the match.</item>
/// </list>
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class GdGame
{
    public const int Players = 4;
    public const int HandSize = 27;

    readonly Random _rng;
    readonly List<GdLogEntry> _log = [];
    readonly List<int> _order = [];
    readonly List<GdTribute> _tributes = [];
    int _passes;
    int _tributeLeader = -1;

    public GdGame(GdSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        for (int s = 0; s < Players; s++) Hands[s] = [];
    }

    public GdSettings Settings { get; }
    public GdPhase Phase { get; private set; }
    public int RoundNumber { get; private set; }
    public int[] Levels { get; } = [2, 2];
    /// <summary>The team whose level is being played this round.</summary>
    public int DeclarerTeam { get; private set; }
    public int Level => Levels[DeclarerTeam];
    public List<int>[] Hands { get; } = new List<int>[Players];
    public int CurrentSeat { get; private set; }
    public GdCombo? LastCombo { get; private set; }
    public int LastSeat { get; private set; } = -1;
    public GdTrickAction?[] Trick { get; } = new GdTrickAction?[Players];
    /// <summary>Seats that have gone out this round, in order.</summary>
    public IReadOnlyList<int> FinishOrder => _order;
    /// <summary>Tribute at the start of this round: who gave what to whom, and what came back.</summary>
    public IReadOnlyList<GdTribute> Tributes => _tributes;
    public bool AntiTribute { get; private set; }
    public List<int> Played { get; } = [];
    public bool[] Ready { get; } = new bool[Players];
    public GdRoundResult? LastResult { get; private set; }
    public int? Winner { get; private set; }
    public IReadOnlyList<GdLogEntry> Log => _log;
    public int PhaseVersion { get; private set; }

    public static int TeamOf(int seat) => seat % 2;
    public static int PartnerOf(int seat) => (seat + 2) % 4;
    public bool IsOut(int seat) => Hands[seat].Count == 0 && Phase == GdPhase.Playing;
    public bool IsLeading(int seat) => Phase == GdPhase.Playing && CurrentSeat == seat && LastCombo is null;

    public void StartMatch()
    {
        RoundNumber = 0;
        Levels[0] = Levels[1] = 2;
        DeclarerTeam = 0;
        Winner = null;
        StartRound(previous: null);
    }

    /// <summary>Test hook: starts a round with fixed hands, no tribute, and <paramref name="leader"/> to lead.</summary>
    internal void StartWithHands(List<int>[] hands, int leader, int[]? levels = null, int declarer = 0)
    {
        if (levels is not null) { Levels[0] = levels[0]; Levels[1] = levels[1]; }
        DeclarerTeam = declarer;
        RoundNumber++;
        ResetRound();
        for (int s = 0; s < Players; s++) Hands[s] = GdCards.SortForDisplay(hands[s], Level);
        BeginPlay(leader);
    }

    void ResetRound()
    {
        _order.Clear();
        _tributes.Clear();
        AntiTribute = false;
        Played.Clear();
        Array.Clear(Trick);
        Array.Clear(Ready);
        LastCombo = null;
        LastSeat = -1;
        _passes = 0;
        _tributeLeader = -1;
    }

    void StartRound(GdRoundResult? previous)
    {
        RoundNumber++;
        ResetRound();
        var pack = GdCards.ShuffledPack(_rng);
        for (int s = 0; s < Players; s++)
            Hands[s] = GdCards.SortForDisplay(pack.Skip(s * HandSize).Take(HandSize), Level);
        _log.Add(new GdLogEntry(GdLogKind.RoundStart, -1, Value: Level, Other: RoundNumber));

        if (previous is null)
        {
            BeginPlay(_rng.Next(Players));
            return;
        }

        int first = previous.Order[0];
        bool doubleDown = previous.Order[1] == PartnerOf(first);
        // Double down: both losers pay. Otherwise the losing player who finished later pays the winner
        // (usually the last player; when the winner's partner came last, the losers' third-placed player).
        var payers = doubleDown
            ? previous.Order.Skip(2).ToList()
            : [previous.Order.Last(s => TeamOf(s) != TeamOf(first))];
        int bigJokers = payers.Sum(p => Hands[p].Count(c => GdCards.Value(c) == GdCards.BigJoker));
        if (bigJokers == 2)
        {
            AntiTribute = true;
            _log.Add(new GdLogEntry(GdLogKind.AntiTribute, payers[0]));
            BeginPlay(first);
            return;
        }

        // Each payer's highest card (never a wild heart).
        var paid = payers.Select(p => (From: p, Card: Hands[p]
                .Where(c => !GdCards.IsWild(c, Level))
                .OrderByDescending(c => GdCards.Order(GdCards.Value(c), Level)).ThenBy(c => c).First()))
            .ToList();
        // The bigger tribute goes to the winner; on a tie, the payer after the winner pays the winner.
        paid = paid.OrderByDescending(x => GdCards.Order(GdCards.Value(x.Card), Level))
                   .ThenBy(x => (x.From - first + 4) % 4).ToList();
        var receivers = doubleDown ? new[] { first, previous.Order[1] } : [first];
        for (int i = 0; i < paid.Count; i++)
        {
            var (from, card) = paid[i];
            int to = receivers[i];
            Hands[from].Remove(card);
            Hands[to].Add(card);
            Hands[to] = GdCards.SortForDisplay(Hands[to], Level);
            _tributes.Add(new GdTribute(from, to, card, null));
            _log.Add(new GdLogEntry(GdLogKind.Tribute, from, to, Card: card));
        }
        _tributeLeader = paid[0].From;
        Phase = GdPhase.Tribute;
        CurrentSeat = -1;
        PhaseVersion++;
    }

    void BeginPlay(int leader)
    {
        Phase = GdPhase.Playing;
        CurrentSeat = leader;
        LastCombo = null;
        LastSeat = -1;
        _passes = 0;
        PhaseVersion++;
    }

    public bool Apply(int seat, GdAction action)
    {
        if (seat is < 0 or >= Players) return false;
        return (Phase, action.Type) switch
        {
            (GdPhase.Tribute, GdActionType.ReturnTribute) => DoReturn(seat, action.Cards is [var card] ? card : -1),
            (GdPhase.Playing, GdActionType.Play) => DoPlay(seat, action.Cards ?? []),
            (GdPhase.Playing, GdActionType.Pass) => DoPass(seat),
            (GdPhase.RoundOver, GdActionType.Ready) => DoReady(seat),
            _ => false,
        };
    }

    // ---------------------------------------------------------------- tribute

    /// <summary>The tribute this seat still has to give a card back for, if any.</summary>
    public GdTribute? PendingReturn(int seat) =>
        Phase == GdPhase.Tribute ? _tributes.FirstOrDefault(t => t.To == seat && t.Returned is null) : null;

    /// <summary>Cards this seat may give back: any card of 10 or lower (any card at all, if it has none).</summary>
    public List<int> ReturnChoices(int seat)
    {
        var low = Hands[seat].Where(c => !GdCards.IsJoker(c) && GdCards.Value(c) <= 10 && !GdCards.IsWild(c, Level)).ToList();
        return low.Count > 0 ? low : [.. Hands[seat]];
    }

    bool DoReturn(int seat, int card)
    {
        if (PendingReturn(seat) is not { } t || !ReturnChoices(seat).Contains(card)) return false;
        Hands[seat].Remove(card);
        Hands[t.From].Add(card);
        Hands[t.From] = GdCards.SortForDisplay(Hands[t.From], Level);
        _tributes[_tributes.IndexOf(t)] = t with { Returned = card };
        _log.Add(new GdLogEntry(GdLogKind.Return, seat, t.From, Card: card));
        if (_tributes.All(x => x.Returned is not null)) BeginPlay(_tributeLeader);
        else PhaseVersion++;
        return true;
    }

    // ---------------------------------------------------------------- play

    /// <summary>How <paramref name="cards"/> would be played by this seat now, or null if not allowed.</summary>
    public GdCombo? CheckPlay(int seat, IReadOnlyList<int> cards)
    {
        if (Phase != GdPhase.Playing || CurrentSeat != seat || cards.Count == 0) return null;
        if (cards.Distinct().Count() != cards.Count || !cards.All(Hands[seat].Contains)) return null;
        return GdCombos.Read(cards, Level, LastCombo);
    }

    int NextActive(int seat)
    {
        for (int i = 1; i <= Players; i++)
        {
            int s = (seat + i) % Players;
            if (Hands[s].Count > 0) return s;
        }
        return seat;
    }

    bool DoPlay(int seat, IReadOnlyList<int> cards)
    {
        if (CheckPlay(seat, cards) is not { } combo) return false;
        foreach (var c in cards) Hands[seat].Remove(c);
        Played.AddRange(cards);
        if (LastCombo is null) Array.Clear(Trick);
        Trick[seat] = new GdTrickAction(false, combo);
        LastCombo = combo;
        LastSeat = seat;
        _passes = 0;
        _log.Add(new GdLogEntry(GdLogKind.Play, seat, Combo: combo));

        if (Hands[seat].Count == 0)
        {
            _order.Add(seat);
            _log.Add(new GdLogEntry(GdLogKind.Out, seat, Value: _order.Count));
            if (Hands[PartnerOf(seat)].Count == 0)
            {
                EndRound();
                PhaseVersion++;
                return true;
            }
        }
        CurrentSeat = NextActive(seat);
        PhaseVersion++;
        return true;
    }

    bool DoPass(int seat)
    {
        if (Phase != GdPhase.Playing || CurrentSeat != seat || LastCombo is null) return false;
        Trick[seat] = new GdTrickAction(true, null);
        _log.Add(new GdLogEntry(GdLogKind.Pass, seat));
        _passes++;
        int others = Enumerable.Range(0, Players).Count(s => s != LastSeat && Hands[s].Count > 0);
        if (_passes >= others)
        {
            // Everyone else passed: the last player leads, or their partner if they have gone out (接风).
            int leader = LastSeat;
            if (Hands[leader].Count == 0)
            {
                leader = Hands[PartnerOf(LastSeat)].Count > 0 ? PartnerOf(LastSeat) : NextActive(LastSeat);
                _log.Add(new GdLogEntry(GdLogKind.PartnerLead, leader, LastSeat));
            }
            CurrentSeat = leader;
            LastCombo = null;
            _passes = 0;
        }
        else CurrentSeat = NextActive(seat);
        PhaseVersion++;
        return true;
    }

    void EndRound()
    {
        var order = _order.ToList();
        for (int i = 1; i <= Players; i++)
        {
            int s = (_order[^1] + i) % Players;
            if (!order.Contains(s)) order.Add(s);
        }
        int first = order[0];
        int team = TeamOf(first);
        int partnerPlace = order.IndexOf(PartnerOf(first));
        int gain = partnerPlace switch { 1 => 3, 2 => 2, _ => 1 };
        var before = (int[])Levels.Clone();
        int levelPlayed = Level;
        bool matchWon = DeclarerTeam == team && Levels[team] >= Settings.TargetLevel && gain >= 2;
        if (!matchWon) Levels[team] = Math.Min(Levels[team] + gain, Settings.TargetLevel);
        DeclarerTeam = team;
        LastResult = new GdRoundResult(order, team, gain, levelPlayed, before, (int[])Levels.Clone(), matchWon,
            Hands.Select(h => (IReadOnlyList<int>)h.ToList()).ToList());
        _log.Add(new GdLogEntry(GdLogKind.RoundWon, first, Value: gain));
        if (matchWon || RoundNumber >= Settings.MaxRounds)
        {
            Winner = matchWon ? team : Levels[0] == Levels[1] ? team : (Levels[0] > Levels[1] ? 0 : 1);
        }
        Array.Clear(Ready);
        Phase = GdPhase.RoundOver;
        CurrentSeat = -1;
    }

    bool DoReady(int seat)
    {
        if (Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r))
        {
            if (Winner is not null) Phase = GdPhase.MatchOver;
            else StartRound(LastResult);
        }
        PhaseVersion++;
        return true;
    }

    /// <summary>What a player who ran out of time does: pass if they may, otherwise lead their lowest card.</summary>
    public GdAction AutoAction(int seat)
    {
        if (Phase == GdPhase.RoundOver) return new GdAction(GdActionType.Ready);
        if (Phase == GdPhase.Tribute)
            return new GdAction(GdActionType.ReturnTribute, [ReturnChoices(seat).OrderBy(c => GdCards.Order(GdCards.Value(c), Level)).First()]);
        if (LastCombo is not null) return new GdAction(GdActionType.Pass);
        var lowest = Hands[seat].Where(c => !GdCards.IsWild(c, Level)).DefaultIfEmpty(Hands[seat][0])
            .OrderBy(c => GdCards.Order(GdCards.Value(c), Level)).First();
        return new GdAction(GdActionType.Play, [lowest]);
    }
}
