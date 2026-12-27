namespace GameWeb.Games.RunFast;

public enum RfPhase { Playing, DealOver, MatchOver }

public enum RfActionType { Play, Pass, Ready }

public sealed record RfAction(RfActionType Type, IReadOnlyList<int>? Cards = null);

public sealed class RfSettings
{
    /// <summary>How many deals make a match.</summary>
    public int Deals { get; init; } = 8;
}

/// <summary>What one seat did in the current trick: played cards, or passed.</summary>
public sealed record RfTrickAction(bool Passed, RfCombo? Combo);

/// <summary>How a deal ended.</summary>
/// <param name="CardsLeft">Cards each player held at the end.</param>
/// <param name="Spring">Players who never played a card (春天): they pay double.</param>
/// <param name="BombPoints">Points from bombs this deal, by seat (already in the scores as they happened).</param>
public sealed record RfDealResult(
    int Winner, int[] CardsLeft, bool[] Spring, int[] CardPoints, int[] BombPoints, int[] Changes, int[] ScoresAfter,
    IReadOnlyList<IReadOnlyList<int>> Hands, bool MatchOver);

public enum RfLogKind { DealStart, Play, Pass, OneCard, Bomb, DealWon }

public sealed record RfLogEntry(RfLogKind Kind, int Seat, int Value = 0, RfCombo? Combo = null);

/// <summary>
/// One Run Fast (跑得快) match for three players, the common 16-card rules:
/// <list type="bullet">
/// <item>48 cards (no jokers, only 2♠ of the 2s, no A♠), 16 each. 3 lowest, then up to A, then 2.</item>
/// <item>Plays: single, pair, pairs in a row (2+), straight (5+), three with two cards, plane (threes in a
/// row, two cards each), and bomb (four of a kind), which beats anything but a higher bomb. As your last
/// cards, three may carry fewer than two.</item>
/// <item>The first deal is led by the holder of 3♠, who must play it; later deals by the last winner.</item>
/// <item>You must beat the last play if you can (有大必压); you may pass only when you can't.</item>
/// <item>When the next player has one card left, a single you play must be your highest card.</item>
/// <item>The first player out wins: each other player pays 1 per card left (nothing for a single card),
/// double for a player who never played a card. A bomb that wins its trick collects 10 from each other player.</item>
/// </list>
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class RfGame
{
    public const int Players = 3;
    public const int HandSize = 16;
    public const int BombBonus = 10;

    readonly Random _rng;
    readonly List<RfLogEntry> _log = [];
    readonly int[] _played = new int[Players];
    readonly int[] _bombPoints = new int[Players];
    int _passes;

    public RfGame(RfSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        for (int s = 0; s < Players; s++) Hands[s] = [];
    }

    public RfSettings Settings { get; }
    public RfPhase Phase { get; private set; }
    public int DealNumber { get; private set; }
    public int[] Scores { get; } = new int[Players];
    public List<int>[] Hands { get; } = new List<int>[Players];
    public int CurrentSeat { get; private set; }
    public RfCombo? LastCombo { get; private set; }
    public int LastSeat { get; private set; } = -1;
    public RfTrickAction?[] Trick { get; } = new RfTrickAction?[Players];
    public bool MustPlayThreeOfSpades { get; private set; }
    public List<int> Played { get; } = [];
    public bool[] Ready { get; } = new bool[Players];
    public RfDealResult? LastResult { get; private set; }
    public IReadOnlyList<int> Winners { get; private set; } = [];
    public IReadOnlyList<RfLogEntry> Log => _log;
    public int PhaseVersion { get; private set; }
    public int CardsPlayed(int seat) => _played[seat];

    public static int NextSeat(int seat) => (seat + 1) % Players;

    public void StartMatch()
    {
        DealNumber = 0;
        Array.Clear(Scores);
        Winners = [];
        LastResult = null;
        StartDeal(null);
    }

    /// <summary>Test hook: fixed hands. With no leader, whoever holds 3♠ leads and must play it.</summary>
    internal void StartWithHands(List<int>[] hands, int? leader = null)
    {
        DealNumber++;
        ResetDeal();
        for (int s = 0; s < Players; s++) Hands[s] = RfCards.SortForDisplay(hands[s]);
        BeginPlay(leader);
    }

    void ResetDeal()
    {
        Played.Clear();
        Array.Clear(Trick);
        Array.Clear(Ready);
        Array.Clear(_played);
        Array.Clear(_bombPoints);
        LastCombo = null;
        LastSeat = -1;
        _passes = 0;
    }

    void StartDeal(int? leader)
    {
        DealNumber++;
        ResetDeal();
        var pack = RfCards.ShuffledPack(_rng);
        for (int s = 0; s < Players; s++) Hands[s] = RfCards.SortForDisplay(pack.Skip(s * HandSize).Take(HandSize));
        BeginPlay(leader);
    }

    void BeginPlay(int? leader)
    {
        MustPlayThreeOfSpades = leader is null;
        int first = leader ?? Array.FindIndex(Hands, h => h.Contains(RfCards.ThreeOfSpades));
        if (first < 0) first = 0;
        _log.Add(new RfLogEntry(RfLogKind.DealStart, first, DealNumber));
        Phase = RfPhase.Playing;
        CurrentSeat = first;
        PhaseVersion++;
    }

    public bool Apply(int seat, RfAction action)
    {
        if (seat is < 0 or >= Players) return false;
        return (Phase, action.Type) switch
        {
            (RfPhase.Playing, RfActionType.Play) => DoPlay(seat, action.Cards ?? []),
            (RfPhase.Playing, RfActionType.Pass) => DoPass(seat),
            (RfPhase.DealOver, RfActionType.Ready) => DoReady(seat),
            _ => false,
        };
    }

    /// <summary>The one-card rule is in force for this seat: the next player has a single card left.</summary>
    public bool NextHasOneCard(int seat) => Hands[NextSeat(seat)].Count == 1;

    public RfCombo? CheckPlay(int seat, IReadOnlyList<int> cards) => CheckPlay(seat, cards, out _);

    /// <param name="reason">Why not: "3s" (the first play must include 3♠), "highest" (the one-card rule), or null.</param>
    public RfCombo? CheckPlay(int seat, IReadOnlyList<int> cards, out string? reason)
    {
        reason = null;
        if (Phase != RfPhase.Playing || CurrentSeat != seat || cards.Count == 0) return null;
        if (cards.Distinct().Count() != cards.Count || !cards.All(Hands[seat].Contains)) return null;
        if (RfCombos.Read(cards, lastCards: cards.Count == Hands[seat].Count) is not { } combo) return null;
        if (LastCombo is not null && !combo.Beats(LastCombo)) return null;
        if (MustPlayThreeOfSpades && !cards.Contains(RfCards.ThreeOfSpades)) { reason = "3s"; return null; }
        if (combo.Kind == RfKind.Single && NextHasOneCard(seat) && RfCards.Rank(combo.Cards[0]) != Hands[seat].Max(RfCards.Rank))
        {
            reason = "highest";
            return null;
        }
        return combo;
    }

    /// <summary>Can this seat beat the last play? Then it may not pass.</summary>
    public bool CanBeat(int seat) =>
        LastCombo is not null && RfCombos.Beating(Hands[seat], LastCombo).Any(p => CheckPlay(seat, p.Cards) is not null);

    bool DoPlay(int seat, IReadOnlyList<int> cards)
    {
        if (CheckPlay(seat, cards) is not { } combo) return false;
        foreach (var c in cards) Hands[seat].Remove(c);
        Played.AddRange(cards);
        _played[seat] += cards.Count;
        MustPlayThreeOfSpades = false;
        if (LastCombo is null) Array.Clear(Trick);
        Trick[seat] = new RfTrickAction(false, combo);
        LastCombo = combo;
        LastSeat = seat;
        _passes = 0;
        _log.Add(new RfLogEntry(RfLogKind.Play, seat, Combo: combo));
        if (Hands[seat].Count == 0)
        {
            if (combo.IsBomb) ScoreBomb(seat);
            EndDeal(seat);
            PhaseVersion++;
            return true;
        }
        if (Hands[seat].Count == 1) _log.Add(new RfLogEntry(RfLogKind.OneCard, seat));
        CurrentSeat = NextSeat(seat);
        PhaseVersion++;
        return true;
    }

    bool DoPass(int seat)
    {
        if (Phase != RfPhase.Playing || CurrentSeat != seat || LastCombo is null || CanBeat(seat)) return false;
        Trick[seat] = new RfTrickAction(true, null);
        _log.Add(new RfLogEntry(RfLogKind.Pass, seat));
        if (++_passes >= Players - 1)
        {
            // The trick is over; a bomb that won it scores.
            if (LastCombo.IsBomb) ScoreBomb(LastSeat);
            CurrentSeat = LastSeat;
            LastCombo = null;
            _passes = 0;
        }
        else CurrentSeat = NextSeat(seat);
        PhaseVersion++;
        return true;
    }

    void ScoreBomb(int seat)
    {
        for (int s = 0; s < Players; s++)
        {
            if (s == seat) continue;
            _bombPoints[s] -= BombBonus;
            _bombPoints[seat] += BombBonus;
        }
        _log.Add(new RfLogEntry(RfLogKind.Bomb, seat, BombBonus * (Players - 1)));
    }

    /// <summary>Points a loser pays for the cards left: one each, nothing for a single card, double if they never played.</summary>
    public static int CardPenalty(int left, bool spring) => left <= 1 ? 0 : left * (spring ? 2 : 1);

    void EndDeal(int winner)
    {
        var left = Hands.Select(h => h.Count).ToArray();
        var spring = Enumerable.Range(0, Players).Select(s => s != winner && _played[s] == 0).ToArray();
        var cardPoints = new int[Players];
        for (int s = 0; s < Players; s++)
        {
            if (s == winner) continue;
            int pay = CardPenalty(left[s], spring[s]);
            cardPoints[s] -= pay;
            cardPoints[winner] += pay;
        }
        var changes = new int[Players];
        for (int s = 0; s < Players; s++)
        {
            changes[s] = cardPoints[s] + _bombPoints[s];
            Scores[s] += changes[s];
        }
        bool over = DealNumber >= Settings.Deals;
        LastResult = new RfDealResult(winner, left, spring, cardPoints, (int[])_bombPoints.Clone(), changes, (int[])Scores.Clone(),
            Hands.Select(h => (IReadOnlyList<int>)h.ToList()).ToList(), over);
        _log.Add(new RfLogEntry(RfLogKind.DealWon, winner, changes[winner]));
        if (over)
        {
            int best = Scores.Max();
            Winners = Enumerable.Range(0, Players).Where(s => Scores[s] == best).ToList();
        }
        Array.Clear(Ready);
        Phase = RfPhase.DealOver;
        CurrentSeat = -1;
    }

    bool DoReady(int seat)
    {
        if (Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r))
        {
            if (LastResult is { MatchOver: true }) Phase = RfPhase.MatchOver;
            else StartDeal(LastResult!.Winner);
        }
        PhaseVersion++;
        return true;
    }

    /// <summary>What a player who ran out of time does: the computer's Beginner play (it must beat if it can).</summary>
    public RfAction AutoAction(int seat) => Phase == RfPhase.DealOver ? new RfAction(RfActionType.Ready) : RfBot.Decide(this, seat, RfLevel.Beginner, new Random(seat));
}
