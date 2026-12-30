using GameWeb.Games.BigTwo;

namespace GameWeb.Games.ChinesePoker;

public enum CpPhase { Arranging, Showdown, MatchOver }

/// <summary>Draft: a complete arrangement the player hasn't confirmed; used if their time runs out.</summary>
public enum CpActionType { Draft, Confirm, Declare, Ready }

public sealed record CpAction(CpActionType Type, CpLayout? Layout = null);

public sealed class CpSettings
{
    /// <summary>How many rounds make a match.</summary>
    public int Rounds { get; init; } = 5;
    /// <summary>May special 13-card hands be declared?</summary>
    public bool Specials { get; init; } = true;
}

/// <summary>What one player showed. With a declared special hand, the layout only sets the cards out.</summary>
public sealed record CpShown(CpLayout Layout, CpSpecial Special)
{
    public int[] Values { get; } = [CpHands.Value(Layout.Front), CpHands.Value(Layout.Middle), CpHands.Value(Layout.Back)];
}

/// <summary>One player against another, from the first player's side.</summary>
/// <param name="Rows">Points won or lost in each row; all 0 when a special hand decided it.</param>
/// <param name="Sweep">1 if they won all three rows, −1 if they lost all three.</param>
public sealed record CpDuel(int[] Rows, int Sweep, int Points)
{
    public CpDuel Reversed() => new(Rows.Select(p => -p).ToArray(), -Sweep, -Points);
}

/// <param name="Duels">Duels[a][b] is a against b, seen from a; null for a against themselves.</param>
public sealed record CpRoundResult(
    IReadOnlyList<CpShown> Shown, CpDuel?[][] Duels, int[] Changes, int[] ScoresAfter, bool MatchOver);

/// <summary>
/// One Chinese Poker (十三張) match for four players, common Hong Kong scoring:
/// <list type="bullet">
/// <item>13 cards each, split into a front row of 3 and a middle and back row of 5. No row may be stronger than
/// the one behind it; the game doesn't accept a layout that breaks this.</item>
/// <item>Everyone arranges at the same time, then each pair of players compares row by row. A row won is 1 point,
/// more for strong hands (<see cref="CpHands.RowPoints"/>); equal rows are worth nothing.</item>
/// <item>Winning all three rows against a player (打槍) adds 3 points.</item>
/// <item>A declared special hand isn't compared: it collects its points from every opponent. If two players
/// declare, the one worth more collects; hands worth the same cancel out.</item>
/// </list>
/// No timers or I/O: the room drives it.
/// </summary>
public sealed class CpGame
{
    public const int Players = 4;
    public const int HandSize = 13;
    public const int SweepBonus = 3;

    readonly Random _rng;
    readonly CpShown?[] _shown = new CpShown?[Players];
    readonly CpLayout?[] _drafts = new CpLayout?[Players];

    public CpGame(CpSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng ?? Random.Shared;
        for (int s = 0; s < Players; s++) Hands[s] = [];
    }

    public CpSettings Settings { get; }
    public CpPhase Phase { get; private set; }
    public int RoundNumber { get; private set; }
    public int[] Scores { get; } = new int[Players];
    public List<int>[] Hands { get; } = new List<int>[Players];
    /// <summary>The special hand each player could declare.</summary>
    public CpSpecial[] Specials { get; } = new CpSpecial[Players];
    public bool[] Ready { get; } = new bool[Players];
    public CpRoundResult? LastResult { get; private set; }
    /// <summary>Seats with the best score once the match is over (more than one on a tie).</summary>
    public IReadOnlyList<int> Winners { get; private set; } = [];
    /// <summary>Goes up when a round starts or ends, not when one player finishes arranging.</summary>
    public int PhaseVersion { get; private set; }

    public bool HasArranged(int seat) => _shown[seat] is not null;
    public CpShown? ShownBy(int seat) => _shown[seat];
    public CpLayout? DraftOf(int seat) => _drafts[seat];

    public void StartMatch()
    {
        RoundNumber = 0;
        Array.Clear(Scores);
        Winners = [];
        LastResult = null;
        StartRound();
    }

    void StartRound()
    {
        var pack = BtCards.ShuffledPack(_rng);
        StartWithHands(Enumerable.Range(0, Players).Select(s => pack.GetRange(s * HandSize, HandSize)).ToArray());
    }

    /// <summary>Starts a round with these hands (tests deal their own).</summary>
    internal void StartWithHands(List<int>[] hands)
    {
        RoundNumber++;
        Array.Clear(_shown);
        Array.Clear(_drafts);
        Array.Clear(Ready);
        for (int s = 0; s < Players; s++)
        {
            Hands[s] = CpHands.SortByRank(hands[s]);
            Specials[s] = Settings.Specials ? CpHands.FindSpecial(Hands[s], out _) : CpSpecial.None;
        }
        Phase = CpPhase.Arranging;
        PhaseVersion++;
    }

    public bool Apply(int seat, CpAction action)
    {
        if (seat is < 0 or >= Players) return false;
        return (Phase, action.Type) switch
        {
            (CpPhase.Arranging, CpActionType.Draft) => DoDraft(seat, action.Layout),
            (CpPhase.Arranging, CpActionType.Confirm) => DoConfirm(seat, action.Layout),
            (CpPhase.Arranging, CpActionType.Declare) => DoDeclare(seat),
            (CpPhase.Showdown, CpActionType.Ready) => DoReady(seat),
            _ => false,
        };
    }

    /// <summary>Is this exactly the player's hand, in a legal order?</summary>
    public bool Accepts(int seat, CpLayout? layout) =>
        layout is { Front: not null, Middle: not null, Back: not null }
        && layout.Front.Count + layout.Middle.Count + layout.Back.Count == HandSize
        && Hands[seat].ToHashSet().SetEquals(layout.All) && layout.IsValid;

    bool DoDraft(int seat, CpLayout? layout)
    {
        if (HasArranged(seat) || !Accepts(seat, layout)) return false;
        _drafts[seat] = layout;
        return true;
    }

    bool DoConfirm(int seat, CpLayout? layout)
    {
        if (HasArranged(seat) || !Accepts(seat, layout)) return false;
        Show(seat, new CpShown(layout!, CpSpecial.None));
        return true;
    }

    bool DoDeclare(int seat)
    {
        if (HasArranged(seat) || Specials[seat] == CpSpecial.None) return false;
        var special = CpHands.FindSpecial(Hands[seat], out var layout);
        Show(seat, new CpShown(layout!, special));
        return true;
    }

    void Show(int seat, CpShown shown)
    {
        _shown[seat] = shown;
        if (_shown.All(s => s is not null)) EndRound();
    }

    /// <summary>Compares two players.</summary>
    public static CpDuel Compare(CpShown a, CpShown b)
    {
        if (a.Special != CpSpecial.None || b.Special != CpSpecial.None)
        {
            int mine = CpHands.SpecialPoints(a.Special), theirs = CpHands.SpecialPoints(b.Special);
            return new CpDuel([0, 0, 0], 0, mine > theirs ? mine : theirs > mine ? -theirs : 0);
        }
        var rows = new int[CpHands.Rows];
        for (int r = 0; r < rows.Length; r++)
            rows[r] = a.Values[r] > b.Values[r] ? CpHands.RowPoints(r, a.Values[r])
                : a.Values[r] < b.Values[r] ? -CpHands.RowPoints(r, b.Values[r]) : 0;
        int sweep = rows.All(p => p > 0) ? 1 : rows.All(p => p < 0) ? -1 : 0;
        return new CpDuel(rows, sweep, rows.Sum() + sweep * SweepBonus);
    }

    void EndRound()
    {
        var shown = _shown.Select(s => s!).ToList();
        var duels = Enumerable.Range(0, Players).Select(_ => new CpDuel?[Players]).ToArray();
        var changes = new int[Players];
        for (int a = 0; a < Players; a++)
            for (int b = a + 1; b < Players; b++)
            {
                var duel = Compare(shown[a], shown[b]);
                duels[a][b] = duel;
                duels[b][a] = duel.Reversed();
                changes[a] += duel.Points;
                changes[b] -= duel.Points;
            }
        for (int s = 0; s < Players; s++) Scores[s] += changes[s];
        bool over = RoundNumber >= Settings.Rounds;
        LastResult = new CpRoundResult(shown, duels, changes, (int[])Scores.Clone(), over);
        if (over)
        {
            int best = Scores.Max();
            Winners = Enumerable.Range(0, Players).Where(s => Scores[s] == best).ToList();
        }
        Phase = CpPhase.Showdown;
        PhaseVersion++;
    }

    bool DoReady(int seat)
    {
        if (Ready[seat]) return false;
        Ready[seat] = true;
        if (Ready.All(r => r))
        {
            if (LastResult!.MatchOver)
            {
                Phase = CpPhase.MatchOver;
                PhaseVersion++;
            }
            else StartRound();
        }
        return true;
    }

    /// <summary>What happens when a player runs out of time: their unconfirmed arrangement, or a suggested one.</summary>
    public CpAction AutoAction(int seat) =>
        Phase == CpPhase.Showdown ? new CpAction(CpActionType.Ready)
        : Specials[seat] != CpSpecial.None && _drafts[seat] is null && CpBot.WorthDeclaring(Hands[seat], Specials[seat]) ? new CpAction(CpActionType.Declare)
        : new CpAction(CpActionType.Confirm, _drafts[seat] ?? CpBot.Suggest(Hands[seat])[0]);
}
