namespace GameWeb.Games.BigTwo;

public enum BtPhase { Playing, DealOver, MatchOver }

public enum BtActionType { Play, Pass, Ready }

public sealed record BtAction(BtActionType Type, IReadOnlyList<int>? Cards = null);

public sealed class BtSettings
{
    /// <summary>How many deals make a match.</summary>
    public int Deals { get; init; } = 8;
    /// <summary>When the next player has one card left, a single must be your highest card.</summary>
    public bool OneCardRule { get; init; } = true;
    /// <summary>A-2-3-4-5 and 2-3-4-5-6 are straights too, the two lowest.</summary>
    public bool LowStraights { get; init; }
}

/// <summary>What one seat did in the current trick: played cards, or passed.</summary>
public sealed record BtTrickAction(bool Passed, BtCombo? Combo);

/// <summary>How a deal ended.</summary>
/// <param name="Penalties">Points each loser paid: one per card left, doubled at 10–12 cards, tripled at 13.</param>
/// <param name="Changes">Score change this deal: the winner collects what the others paid.</param>
public sealed record BtDealResult(
    int Winner, int[] CardsLeft, int[] Penalties, int[] Changes, int[] ScoresAfter,
    IReadOnlyList<IReadOnlyList<int>> Hands, bool MatchOver);

public enum BtLogKind { DealStart, Play, Pass, LastCard, DealWon }

public sealed record BtLogEntry(BtLogKind Kind, int Seat, int Value = 0, BtCombo? Combo = null);

/// <summary>
/// One Big Two (锄大地 / 大老二) match for four players, Hong Kong rules:
/// <list type="bullet">
/// <item>13 cards each. Cards rank 3 lowest up to A, then 2; suits ♦ &lt; ♣ &lt; ♥ &lt; ♠.</item>
/// <item>Plays: single, pair, three of a kind, or a five-card hand: straight &lt; flush &lt; full house
/// &lt; four of a kind with one card &lt; straight flush. A play is beaten by a higher play of the same
/// number of cards.</item>
/// <item>In the first deal, whoever holds 3♦ leads, and their play must include it. Later deals are
/// led by the last winner.</item>
/// <item>Players may pass and still play later in the same trick. When the other three pass in a row,
/// the last player leads anything.</item>
/// <item>When the next player has one card left, a single you play must be your highest card.</item>
/// <item>The first player out wins the deal. Every other player pays one point per card left,
/// double with 10–12 cards and triple with all 13.</item>
/// </list>
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class BtGame
{
    public const int Players = 4;
    public const int HandSize = 13;

    readonly Random _rng;
    readonly List<BtLogEntry> _log = [];
    int _passes;

    public BtGame(BtSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        for (int s = 0; s < Players; s++) Hands[s] = [];
    }

    public BtSettings Settings { get; }
    public BtPhase Phase { get; private set; }
    public int DealNumber { get; private set; }
    public int[] Scores { get; } = new int[Players];
    public List<int>[] Hands { get; } = new List<int>[Players];
    public int CurrentSeat { get; private set; }
    public BtCombo? LastCombo { get; private set; }
    public int LastSeat { get; private set; } = -1;
    /// <summary>Players who have passed since the last play.</summary>
    public int PassesInRow => _passes;
    public BtTrickAction?[] Trick { get; } = new BtTrickAction?[Players];
    /// <summary>True until the opening play of the match, which must include 3♦.</summary>
    public bool MustPlayThreeOfDiamonds { get; private set; }
    public List<int> Played { get; } = [];
    public bool[] Ready { get; } = new bool[Players];
    public BtDealResult? LastResult { get; private set; }
    /// <summary>Seats with the best score once the match is over (more than one on a tie).</summary>
    public IReadOnlyList<int> Winners { get; private set; } = [];
    public IReadOnlyList<BtLogEntry> Log => _log;
    public int PhaseVersion { get; private set; }

    public static int NextSeat(int seat) => (seat + 1) % Players;
    public bool IsLeading(int seat) => Phase == BtPhase.Playing && CurrentSeat == seat && LastCombo is null;

    public void StartMatch()
    {
        DealNumber = 0;
        Array.Clear(Scores);
        Winners = [];
        LastResult = null;
        StartDeal(leader: null);
    }

    /// <summary>Test hook: a deal with fixed hands. With no leader, whoever holds 3♦ leads and must play it.</summary>
    internal void StartWithHands(List<int>[] hands, int? leader = null)
    {
        DealNumber++;
        ResetDeal();
        for (int s = 0; s < Players; s++) Hands[s] = BtCards.SortForDisplay(hands[s]);
        BeginPlay(leader);
    }

    void ResetDeal()
    {
        Played.Clear();
        Array.Clear(Trick);
        Array.Clear(Ready);
        LastCombo = null;
        LastSeat = -1;
        _passes = 0;
    }

    void StartDeal(int? leader)
    {
        DealNumber++;
        ResetDeal();
        var pack = BtCards.ShuffledPack(_rng);
        for (int s = 0; s < Players; s++)
            Hands[s] = BtCards.SortForDisplay(pack.Skip(s * HandSize).Take(HandSize));
        BeginPlay(leader);
    }

    void BeginPlay(int? leader)
    {
        MustPlayThreeOfDiamonds = leader is null;
        int first = leader ?? Array.FindIndex(Hands, h => h.Contains(BtCards.ThreeOfDiamonds));
        _log.Add(new BtLogEntry(BtLogKind.DealStart, first, DealNumber));
        Phase = BtPhase.Playing;
        CurrentSeat = first;
        PhaseVersion++;
    }

    public bool Apply(int seat, BtAction action)
    {
        if (seat is < 0 or >= Players) return false;
        return (Phase, action.Type) switch
        {
            (BtPhase.Playing, BtActionType.Play) => DoPlay(seat, action.Cards ?? []),
            (BtPhase.Playing, BtActionType.Pass) => DoPass(seat),
            (BtPhase.DealOver, BtActionType.Ready) => DoReady(seat),
            _ => false,
        };
    }

    /// <summary>Is the one-card rule in force for this seat's play: the next player has a single card left?</summary>
    public bool NextHasOneCard(int seat) => Settings.OneCardRule && Hands[NextSeat(seat)].Count == 1;

    /// <summary>How <paramref name="cards"/> would be played by this seat now, or null if not allowed.</summary>
    public BtCombo? CheckPlay(int seat, IReadOnlyList<int> cards) => CheckPlay(seat, cards, out _);

    /// <param name="reason">Why the play is not allowed: "3d" (must include 3♦), "highest" (one-card rule), or null.</param>
    public BtCombo? CheckPlay(int seat, IReadOnlyList<int> cards, out string? reason)
    {
        reason = null;
        if (Phase != BtPhase.Playing || CurrentSeat != seat || cards.Count == 0) return null;
        if (cards.Distinct().Count() != cards.Count || !cards.All(Hands[seat].Contains)) return null;
        if (BtCombos.Read(cards, Settings.LowStraights) is not { } combo) return null;
        if (LastCombo is not null && !combo.Beats(LastCombo)) return null;
        if (MustPlayThreeOfDiamonds && !cards.Contains(BtCards.ThreeOfDiamonds)) { reason = "3d"; return null; }
        if (combo.Kind == BtKind.Single && NextHasOneCard(seat) && combo.Cards[0] != Hands[seat].MaxBy(BtCards.Power))
        {
            reason = "highest";
            return null;
        }
        return combo;
    }

    bool DoPlay(int seat, IReadOnlyList<int> cards)
    {
        if (CheckPlay(seat, cards) is not { } combo) return false;
        foreach (var c in cards) Hands[seat].Remove(c);
        Played.AddRange(cards);
        MustPlayThreeOfDiamonds = false;
        if (LastCombo is null) Array.Clear(Trick);
        Trick[seat] = new BtTrickAction(false, combo);
        LastCombo = combo;
        LastSeat = seat;
        _passes = 0;
        _log.Add(new BtLogEntry(BtLogKind.Play, seat, Combo: combo));

        if (Hands[seat].Count == 0)
        {
            EndDeal(seat);
            PhaseVersion++;
            return true;
        }
        if (Hands[seat].Count == 1) _log.Add(new BtLogEntry(BtLogKind.LastCard, seat));
        CurrentSeat = NextSeat(seat);
        PhaseVersion++;
        return true;
    }

    bool DoPass(int seat)
    {
        if (Phase != BtPhase.Playing || CurrentSeat != seat || LastCombo is null) return false;
        Trick[seat] = new BtTrickAction(true, null);
        _log.Add(new BtLogEntry(BtLogKind.Pass, seat));
        if (++_passes >= Players - 1)
        {
            CurrentSeat = LastSeat;
            LastCombo = null;
            _passes = 0;
        }
        else CurrentSeat = NextSeat(seat);
        PhaseVersion++;
        return true;
    }

    /// <summary>Points a player pays for the cards left in their hand.</summary>
    public static int Penalty(int cardsLeft) => cardsLeft switch
    {
        13 => 39,
        >= 10 => cardsLeft * 2,
        _ => cardsLeft,
    };

    void EndDeal(int winner)
    {
        var left = Hands.Select(h => h.Count).ToArray();
        var penalties = left.Select(Penalty).ToArray();
        var changes = new int[Players];
        for (int s = 0; s < Players; s++)
        {
            if (s == winner) continue;
            changes[s] = -penalties[s];
            changes[winner] += penalties[s];
        }
        for (int s = 0; s < Players; s++) Scores[s] += changes[s];
        bool over = DealNumber >= Settings.Deals;
        LastResult = new BtDealResult(winner, left, penalties, changes, (int[])Scores.Clone(),
            Hands.Select(h => (IReadOnlyList<int>)h.ToList()).ToList(), over);
        _log.Add(new BtLogEntry(BtLogKind.DealWon, winner, changes[winner]));
        if (over)
        {
            int best = Scores.Max();
            Winners = Enumerable.Range(0, Players).Where(s => Scores[s] == best).ToList();
        }
        Array.Clear(Ready);
        Phase = BtPhase.DealOver;
        CurrentSeat = -1;
    }

    bool DoReady(int seat)
    {
        if (Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r))
        {
            if (LastResult is { MatchOver: true }) Phase = BtPhase.MatchOver;
            else StartDeal(LastResult!.Winner);
        }
        PhaseVersion++;
        return true;
    }

    /// <summary>What a player who ran out of time does: pass if they may, otherwise lead their lowest allowed single.</summary>
    public BtAction AutoAction(int seat)
    {
        if (Phase == BtPhase.DealOver) return new BtAction(BtActionType.Ready);
        if (LastCombo is not null) return new BtAction(BtActionType.Pass);
        var hand = Hands[seat].OrderBy(BtCards.Power).ToList();
        var card = MustPlayThreeOfDiamonds ? BtCards.ThreeOfDiamonds : NextHasOneCard(seat) ? hand[^1] : hand[0];
        return new BtAction(BtActionType.Play, [card]);
    }
}
