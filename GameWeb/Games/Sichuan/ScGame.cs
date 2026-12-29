using System.Security.Cryptography;
using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Sichuan;

public enum ScPhase { NotStarted, ChooseMissing, Turn, Claim, RobKong, HandOver, MatchOver }

public enum ScActionType { ChooseMissing, Discard, SelfDrawWin, ConcealedKong, AddKong, Win, Pung, Kong, Pass, Ready }

/// <summary>A player action. ChooseMissing: Tile is the suit (0 characters, 1 dots, 2 bamboo).</summary>
public readonly record struct ScAction(ScActionType Type, int Tile = -1);

public sealed class ScSettings
{
    /// <summary>Fan cap (封顶): a hand is worth at most 2^MaxFan points from each payer.</summary>
    public int MaxFan { get; set; } = 4;
    /// <summary>Hands in a match.</summary>
    public int Hands { get; set; } = 4;
}

public enum ScLogKind
{
    HandStart, MissingChosen, ConcealedKong, AddKong, Pung, Kong, SelfDrawWin, DiscardWin, RobKongWin,
    WallEmpty, FlowerPig, NotReady, MatchOver,
}

/// <summary>A game event, kept as data so each viewer can read it in their own language.</summary>
public readonly record struct ScLogEntry(ScLogKind Kind, int Seat = -1, int Other = -1, int Tile = -1, int Value = 0);

public sealed class ScPlayer
{
    public List<int> Hand { get; } = [];
    public List<Meld> Melds { get; } = [];
    public List<DiscardTile> Discards { get; } = [];
    public int Score { get; set; }
    /// <summary>The suit declared missing (定缺) this hand, or -1 while still choosing.</summary>
    public int Missing { get; set; } = -1;
    /// <summary>0 while still playing; 1, 2, 3 once this player has won (in order).</summary>
    public int WinOrder { get; set; }
    /// <summary>Set after passing up a win; cleared on this player's next turn (过水不胡).</summary>
    public bool PassedWin { get; set; }
    /// <summary>Tiles drawn this hand (for the heavenly and earthly hands).</summary>
    public int Draws { get; set; }
    public bool Active => WinOrder == 0;
}

public sealed class ScTurnOptions
{
    public bool CanSelfDraw { get; init; }
    public ScScore? SelfDrawScore { get; init; }
    public IReadOnlyList<int> ConcealedKongs { get; init; } = [];
    public IReadOnlyList<int> AddKongs { get; init; } = [];
    /// <summary>Tiles that may be discarded now: only missing-suit tiles while any are held.</summary>
    public IReadOnlyList<int> Discardable { get; init; } = [];
    public bool MustDiscardMissing { get; init; }
}

public sealed class ScClaimOptions
{
    public int Tile { get; init; }
    public int FromSeat { get; init; }
    public bool Win { get; init; }
    public ScScore? WinScore { get; init; }
    public bool Pung { get; init; }
    public bool Kong { get; init; }
    public bool Any => Win || Pung || Kong;
}

public enum ScPayKind { DiscardWin, SelfDraw, ExposedKong, AddKong, ConcealedKong, FlowerPig, NotReady, KongRefund }

public sealed record ScPayment(ScPayKind Kind, int From, int To, int Amount);

/// <param name="Discarder">The player who paid alone (discard or robbed kong), or -1 for a self-drawn win.</param>
public sealed record ScWin(int Winner, int Discarder, int Tile, ScScore Score, int Order, bool RobbedKong,
    IReadOnlyList<int> Hand, IReadOnlyList<Meld> Melds);

public sealed class ScHandResult
{
    public IReadOnlyList<ScWin> Wins { get; init; } = [];
    public IReadOnlyList<ScPayment> Payments { get; init; } = [];
    public int[] Delta { get; init; } = new int[4];
    public List<int>[] Hands { get; init; } = [];
    public List<Meld>[] Melds { get; init; } = [];
    public int[] Missing { get; init; } = new int[4];
    public bool WallEmptied { get; init; }
}

/// <summary>
/// Sichuan mahjong, blood-battle rules (血战到底), for four seats. Purely logical: no timers, no I/O.
/// 108 tiles (characters, dots, bamboo), no chows. Each player declares one suit missing and must
/// discard it before they can win. Play goes on after a win until three players have won or the wall
/// is empty; kongs are paid at once and a drawn hand is settled by who was ready.
/// </summary>
public sealed class ScGame
{
    public const int Seats = 4;
    public const int TileKinds = 27;

    readonly Random? _rng;
    readonly List<int> _wall = [];
    readonly ScClaimOptions?[] _claimOptions = new ScClaimOptions?[Seats];
    readonly ScAction?[] _claimResponses = new ScAction?[Seats];
    readonly List<ScLogEntry> _log = [];
    readonly List<ScWin> _wins = [];
    readonly List<ScPayment> _payments = [];
    bool _justDrew;
    bool _drewReplacement;
    bool _discardAfterKong;
    int _discardCount;
    bool _noClaimsYet;
    int _kongSeat = -1;
    int _kongTile = -1;
    int _nextDealer = -1;

    public ScGame(ScSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng;
        for (int i = 0; i < Seats; i++) Players[i] = new ScPlayer();
    }

    public ScSettings Settings { get; }
    public ScPlayer[] Players { get; } = new ScPlayer[Seats];
    public ScPhase Phase { get; private set; } = ScPhase.NotStarted;
    public int Dealer { get; private set; }
    public int HandNumber { get; private set; }
    public int CurrentSeat { get; private set; }
    public int? DrawnTile { get; private set; }
    public int LastDiscard { get; private set; } = -1;
    public int LastDiscarder { get; private set; } = -1;
    public int WallCount => _wall.Count;
    public ScHandResult? LastResult { get; private set; }
    public bool[] Ready { get; } = new bool[Seats];
    public IReadOnlyList<ScLogEntry> Log => _log;
    /// <summary>Wins so far in the hand being played.</summary>
    public IReadOnlyList<ScWin> Wins => _wins;
    /// <summary>Points that changed hands so far in the hand being played.</summary>
    public IReadOnlyList<ScPayment> Payments => _payments;
    /// <summary>Changes only when the phase or the seat to act changes (used for timers).</summary>
    public int PhaseVersion { get; private set; }

    public int ActiveCount => Players.Count(p => p.Active);
    public bool AllChoseMissing => Players.All(p => p.Missing >= 0);

    public ScClaimOptions? GetClaimOptions(int seat) =>
        Phase is ScPhase.Claim or ScPhase.RobKong && _claimResponses[seat] is null ? _claimOptions[seat] : null;

    public bool HasResponded(int seat) => _claimResponses[seat] is not null;

    /// <summary>Seats that still owe a response in the current claim window.</summary>
    public IEnumerable<int> PendingClaimSeats()
    {
        if (Phase is not (ScPhase.Claim or ScPhase.RobKong)) yield break;
        for (int s = 0; s < Seats; s++)
            if (_claimOptions[s] is not null && _claimResponses[s] is null) yield return s;
    }

    public void StartMatch()
    {
        foreach (var p in Players) p.Score = 0;
        Dealer = 0;
        HandNumber = 0;
        _log.Clear();
        StartHand();
    }

    void StartHand()
    {
        _wall.Clear();
        for (int k = 0; k < TileKinds; k++)
            for (int n = 0; n < 4; n++) _wall.Add(k);
        if (_rng is null) RandomNumberGenerator.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_wall));
        else
            for (int i = _wall.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (_wall[i], _wall[j]) = (_wall[j], _wall[i]);
            }
        var hands = Enumerable.Range(0, Seats).Select(_ => new List<int>()).ToArray();
        for (int round = 0; round < 13; round++)
            for (int i = 0; i < Seats; i++)
            {
                hands[(Dealer + i) % Seats].Add(_wall[0]);
                _wall.RemoveAt(0);
            }
        BeginHand(hands);
    }

    void BeginHand(List<int>[] hands)
    {
        HandNumber++;
        for (int s = 0; s < Seats; s++)
        {
            var p = Players[s];
            p.Hand.Clear(); p.Melds.Clear(); p.Discards.Clear();
            p.Hand.AddRange(hands[s]);
            p.Hand.Sort();
            p.Missing = -1;
            p.WinOrder = 0;
            p.PassedWin = false;
            p.Draws = 0;
        }
        LastResult = null;
        LastDiscard = -1;
        LastDiscarder = -1;
        DrawnTile = null;
        Array.Clear(Ready);
        ClearClaims();
        _wins.Clear();
        _payments.Clear();
        _discardCount = 0;
        _noClaimsYet = true;
        _justDrew = _drewReplacement = _discardAfterKong = false;
        _nextDealer = -1;
        CurrentSeat = Dealer;
        AddLog(new(ScLogKind.HandStart, Dealer, Value: HandNumber));
        Phase = ScPhase.ChooseMissing;
        NewPhase();
    }

    /// <summary>
    /// Test hook: starts a hand with fixed 13-tile hands and missing suits already chosen;
    /// the dealer then draws wall[0]. Replacement draws come from the end of the wall.
    /// </summary>
    internal void StartWithTiles(List<int>[] hands, List<int> wall, int[] missing, int dealer = 0)
    {
        Dealer = dealer;
        _wall.Clear();
        _wall.AddRange(wall);
        BeginHand(hands);
        for (int s = 0; s < Seats; s++) Players[s].Missing = missing[s];
        AddLog(new(ScLogKind.MissingChosen));
        Draw(Dealer, false);
    }

    /// <summary>The suit with the fewest tiles in this hand: the usual choice to declare missing.</summary>
    public static int SuggestMissing(IReadOnlyList<int> hand)
    {
        var perSuit = new int[3];
        foreach (var t in hand) perSuit[ScScoring.SuitOf(t)]++;
        int best = 0;
        for (int s = 1; s < 3; s++) if (perSuit[s] < perSuit[best]) best = s;
        return best;
    }

    void Draw(int seat, bool replacement)
    {
        if (_wall.Count == 0)
        {
            EndHand(wallEmptied: true);
            return;
        }
        int t;
        if (replacement) { t = _wall[^1]; _wall.RemoveAt(_wall.Count - 1); }
        else { t = _wall[0]; _wall.RemoveAt(0); }
        var p = Players[seat];
        p.Hand.Add(t);
        p.Hand.Sort();
        p.Draws++;
        p.PassedWin = false;
        DrawnTile = t;
        _justDrew = true;
        _drewReplacement = replacement;
        CurrentSeat = seat;
        Phase = ScPhase.Turn;
        NewPhase();
    }

    public ScTurnOptions? GetTurnOptions(int seat)
    {
        if (Phase != ScPhase.Turn || seat != CurrentSeat) return null;
        var p = Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        ScScore? score = null;
        if (_justDrew && DrawnTile is int dt)
        {
            score = Evaluate(seat, counts, dt, selfDrawn: true, robbing: false);
        }
        var concealed = new List<int>();
        var add = new List<int>();
        if (_wall.Count > 0)
        {
            for (int k = 0; k < TileKinds; k++)
                if (counts[k] == 4 && ScScoring.SuitOf(k) != p.Missing) concealed.Add(k);
            foreach (var m in p.Melds)
                if (m.Type == MeldType.Pung && counts[m.Tile] > 0) add.Add(m.Tile);
        }
        bool mustMissing = ScScoring.HoldsSuit(counts, p.Missing);
        var discardable = p.Hand.Where(t => !mustMissing || ScScoring.SuitOf(t) == p.Missing).Distinct().ToList();
        return new ScTurnOptions
        {
            CanSelfDraw = score is not null,
            SelfDrawScore = score,
            ConcealedKongs = concealed,
            AddKongs = add,
            Discardable = discardable,
            MustDiscardMissing = mustMissing,
        };
    }

    /// <summary>What a player's ready hand is waiting for, from what that player can see. Never a tile of the missing suit.</summary>
    public MjWaits WaitsOf(int seat)
    {
        var p = Players[seat];
        return new MjWaits(p.Hand, p.Melds, MjWaits.OnTable(Players.Select(x => (x.Discards.AsEnumerable(), x.Melds.AsEnumerable()))),
            counts => ScScoring.HoldsSuit(counts, p.Missing) ? 8 : ScBot.Shanten(counts, p.Melds.Count),
            (_, _) => p.PassedWin ? MjWaitWin.SelfDraw : MjWaitWin.Any);
    }

    ScScore? Evaluate(int seat, int[] counts, int winTile, bool selfDrawn, bool robbing)
    {
        var p = Players[seat];
        return ScScoring.Evaluate(new ScWinContext
        {
            Concealed = counts,
            Melds = p.Melds,
            MissingSuit = p.Missing,
            WinTile = winTile,
            SelfDrawn = selfDrawn,
            KongReplacement = selfDrawn && _drewReplacement,
            AfterKongDiscard = !selfDrawn && !robbing && _discardAfterKong,
            RobbingKong = robbing,
            LastTile = selfDrawn && _wall.Count == 0,
            Heavenly = selfDrawn && seat == Dealer && p.Draws == 1 && _discardCount == 0,
            Earthly = selfDrawn && seat != Dealer && p.Draws == 1 && _noClaimsYet,
            MaxFan = Settings.MaxFan,
        });
    }

    /// <summary>Applies an action; returns false (and changes nothing) if it is not legal now.</summary>
    public bool Apply(int seat, ScAction a)
    {
        if (seat is < 0 or >= Seats) return false;
        switch (Phase)
        {
            case ScPhase.ChooseMissing when a.Type == ScActionType.ChooseMissing:
                if (Players[seat].Missing >= 0 || a.Tile is < 0 or > 2) return false;
                Players[seat].Missing = a.Tile;
                if (AllChoseMissing)
                {
                    AddLog(new(ScLogKind.MissingChosen));
                    Draw(Dealer, false);
                }
                return true;
            case ScPhase.Turn when seat == CurrentSeat:
                return ApplyTurn(seat, a);
            case ScPhase.Claim or ScPhase.RobKong:
                return ApplyClaim(seat, a);
            case ScPhase.HandOver when a.Type == ScActionType.Ready:
                if (Ready[seat]) return false;
                Ready[seat] = true;
                if (Ready.All(r => r)) NextHand();
                return true;
            default:
                return false;
        }
    }

    bool ApplyTurn(int seat, ScAction a)
    {
        var p = Players[seat];
        switch (a.Type)
        {
            case ScActionType.Discard:
            {
                var opts = GetTurnOptions(seat)!;
                if (!opts.Discardable.Contains(a.Tile) || !p.Hand.Remove(a.Tile)) return false;
                p.Discards.Add(new DiscardTile(a.Tile));
                LastDiscard = a.Tile;
                LastDiscarder = seat;
                _discardCount++;
                _discardAfterKong = _drewReplacement;
                _justDrew = false;
                _drewReplacement = false;
                DrawnTile = null;
                OpenClaimWindow(seat, a.Tile);
                return true;
            }
            case ScActionType.SelfDrawWin:
            {
                var opts = GetTurnOptions(seat);
                if (opts is not { CanSelfDraw: true } || DrawnTile is not int dt) return false;
                RecordWin(seat, -1, dt, opts.SelfDrawScore!, robbed: false);
                AddLog(new(ScLogKind.SelfDrawWin, seat, Tile: dt, Value: opts.SelfDrawScore!.Fan));
                if (_nextDealer < 0) _nextDealer = seat;
                ContinueAfterWins(seat);
                return true;
            }
            case ScActionType.ConcealedKong:
            {
                var opts = GetTurnOptions(seat);
                if (opts is null || !opts.ConcealedKongs.Contains(a.Tile)) return false;
                p.Hand.RemoveAll(t => t == a.Tile);
                p.Melds.Add(new Meld(MeldType.Kong, a.Tile, Concealed: true));
                _noClaimsYet = false;
                foreach (var other in ActiveOthers(seat)) Pay(ScPayKind.ConcealedKong, other, seat, 2);
                AddLog(new(ScLogKind.ConcealedKong, seat));
                Draw(seat, true);
                return true;
            }
            case ScActionType.AddKong:
            {
                var opts = GetTurnOptions(seat);
                if (opts is null || !opts.AddKongs.Contains(a.Tile)) return false;
                p.Hand.Remove(a.Tile);
                _justDrew = false;
                DrawnTile = null;
                _kongSeat = seat;
                _kongTile = a.Tile;
                ClearClaims();
                bool anyRob = false;
                foreach (var s in ActiveOthers(seat))
                {
                    if (Players[s].PassedWin) continue;
                    var counts = Tiles.ToCounts(Players[s].Hand);
                    counts[a.Tile]++;
                    var score = Evaluate(s, counts, a.Tile, selfDrawn: false, robbing: true);
                    if (score is not null)
                    {
                        _claimOptions[s] = new ScClaimOptions { Tile = a.Tile, FromSeat = seat, Win = true, WinScore = score };
                        anyRob = true;
                    }
                }
                if (anyRob)
                {
                    Phase = ScPhase.RobKong;
                    CurrentSeat = seat;
                    NewPhase();
                }
                else CompleteAddKong();
                return true;
            }
            default:
                return false;
        }
    }

    IEnumerable<int> ActiveOthers(int seat)
    {
        for (int i = 1; i < Seats; i++)
        {
            int s = (seat + i) % Seats;
            if (Players[s].Active) yield return s;
        }
    }

    /// <summary>The next seat after this one that is still playing.</summary>
    int NextActive(int seat)
    {
        for (int i = 1; i <= Seats; i++)
        {
            int s = (seat + i) % Seats;
            if (Players[s].Active) return s;
        }
        return seat;
    }

    void Pay(ScPayKind kind, int from, int to, int amount)
    {
        if (amount <= 0 || from == to) return;
        _payments.Add(new ScPayment(kind, from, to, amount));
        Players[from].Score -= amount;
        Players[to].Score += amount;
    }

    void RecordWin(int seat, int discarder, int tile, ScScore score, bool robbed)
    {
        var p = Players[seat];
        if (discarder >= 0)
        {
            p.Hand.Add(tile);
            p.Hand.Sort();
            Pay(ScPayKind.DiscardWin, discarder, seat, score.Points);
        }
        else
        {
            foreach (var other in ActiveOthers(seat)) Pay(ScPayKind.SelfDraw, other, seat, score.Points);
        }
        p.WinOrder = _wins.Count + 1;
        _wins.Add(new ScWin(seat, discarder, tile, score, p.WinOrder, robbed, p.Hand.ToList(), p.Melds.ToList()));
        _noClaimsYet = false;
    }

    /// <summary>After one or more wins: the hand ends once one player is left, otherwise play moves on.</summary>
    void ContinueAfterWins(int lastWinner)
    {
        ClearClaims();
        DrawnTile = null;
        _justDrew = false;
        if (ActiveCount <= 1) EndHand(wallEmptied: false);
        else Draw(NextActive(lastWinner), false);
    }

    void CompleteAddKong()
    {
        var p = Players[_kongSeat];
        int idx = p.Melds.FindIndex(m => m.Type == MeldType.Pung && m.Tile == _kongTile);
        p.Melds[idx] = p.Melds[idx] with { Type = MeldType.Kong };
        _noClaimsYet = false;
        int seat = _kongSeat;
        foreach (var other in ActiveOthers(seat)) Pay(ScPayKind.AddKong, other, seat, 1);
        AddLog(new(ScLogKind.AddKong, seat, Tile: _kongTile));
        _kongSeat = -1;
        _kongTile = -1;
        ClearClaims();
        Draw(seat, true);
    }

    void OpenClaimWindow(int discarder, int tile)
    {
        ClearClaims();
        bool any = false;
        foreach (var s in ActiveOthers(discarder))
        {
            var o = ComputeClaim(s, tile, discarder);
            if (o.Any)
            {
                _claimOptions[s] = o;
                any = true;
            }
        }
        if (any)
        {
            Phase = ScPhase.Claim;
            CurrentSeat = discarder;
            NewPhase();
        }
        else Draw(NextActive(discarder), false);
    }

    ScClaimOptions ComputeClaim(int seat, int tile, int discarder)
    {
        var p = Players[seat];
        var counts = Tiles.ToCounts(p.Hand);
        counts[tile]++;
        var score = p.PassedWin ? null : Evaluate(seat, counts, tile, selfDrawn: false, robbing: false);
        counts[tile]--;
        bool wallLeft = _wall.Count > 0;
        bool usable = ScScoring.SuitOf(tile) != p.Missing;
        return new ScClaimOptions
        {
            Tile = tile,
            FromSeat = discarder,
            Win = score is not null,
            WinScore = score,
            Pung = wallLeft && usable && counts[tile] >= 2,
            Kong = wallLeft && usable && counts[tile] >= 3,
        };
    }

    bool ApplyClaim(int seat, ScAction a)
    {
        var o = _claimOptions[seat];
        if (o is null || _claimResponses[seat] is not null) return false;
        bool ok = a.Type switch
        {
            ScActionType.Pass => true,
            ScActionType.Win => o.Win,
            ScActionType.Pung => o.Pung && Phase == ScPhase.Claim,
            ScActionType.Kong => o.Kong && Phase == ScPhase.Claim,
            _ => false,
        };
        if (!ok) return false;
        if (a.Type != ScActionType.Win && o.Win) Players[seat].PassedWin = true;
        _claimResponses[seat] = a;
        if (!PendingClaimSeats().Any()) ResolveClaims();
        return true;
    }

    void ResolveClaims()
    {
        bool robbing = Phase == ScPhase.RobKong;
        int from = robbing ? _kongSeat : LastDiscarder;
        int tile = robbing ? _kongTile : LastDiscard;

        // Every player who calls a win takes it (一炮多响), in seat order after the discarder.
        var winners = new List<int>();
        for (int i = 1; i < Seats; i++)
        {
            int s = (from + i) % Seats;
            if (_claimResponses[s] is { Type: ScActionType.Win }) winners.Add(s);
        }
        if (winners.Count > 0)
        {
            if (!robbing) Players[from].Discards[^1].Claimed = true;
            foreach (var s in winners)
            {
                var score = _claimOptions[s]!.WinScore!;
                RecordWin(s, from, tile, score, robbed: robbing);
                AddLog(new(robbing ? ScLogKind.RobKongWin : ScLogKind.DiscardWin, s, from, tile, score.Fan));
            }
            if (_nextDealer < 0) _nextDealer = winners.Count > 1 ? from : winners[0];
            _kongSeat = _kongTile = -1;
            _discardAfterKong = false;
            ContinueAfterWins(winners[^1]);
            return;
        }

        if (robbing)
        {
            CompleteAddKong();
            return;
        }

        var discards = Players[from].Discards;
        for (int i = 1; i < Seats; i++)
        {
            int s = (from + i) % Seats;
            if (_claimResponses[s] is { Type: ScActionType.Kong or ScActionType.Pung } r)
            {
                discards[^1].Claimed = true;
                var hand = Players[s].Hand;
                bool kong = r.Type == ScActionType.Kong;
                for (int n = 0; n < (kong ? 3 : 2); n++) hand.Remove(tile);
                Players[s].Melds.Add(new Meld(kong ? MeldType.Kong : MeldType.Pung, tile, false, tile, from));
                _noClaimsYet = false;
                _discardAfterKong = false;
                AddLog(new(kong ? ScLogKind.Kong : ScLogKind.Pung, s, from, tile));
                ClearClaims();
                if (kong)
                {
                    Pay(ScPayKind.ExposedKong, from, s, 2);
                    Draw(s, true);
                }
                else StartClaimedTurn(s);
                return;
            }
        }
        ClearClaims();
        _discardAfterKong = false;
        Draw(NextActive(from), false);
    }

    void StartClaimedTurn(int seat)
    {
        CurrentSeat = seat;
        Phase = ScPhase.Turn;
        DrawnTile = null;
        _justDrew = false;
        _drewReplacement = false;
        Players[seat].PassedWin = false;
        NewPhase();
    }

    /// <summary>
    /// Ends the hand. If the wall ran out with two or more players left, settles it: a player still
    /// holding their missing suit (花猪) pays every other player still in the cap; a player who is not
    /// ready pays each ready player what that player could have won (查大叫); and players who are
    /// not ready hand back the kong money they collected this hand (退税).
    /// </summary>
    void EndHand(bool wallEmptied)
    {
        ClearClaims();
        DrawnTile = null;
        _justDrew = false;
        if (wallEmptied)
        {
            AddLog(new(ScLogKind.WallEmpty));
            SettleDrawnHand();
        }
        var delta = new int[Seats];
        foreach (var pay in _payments)
        {
            delta[pay.From] -= pay.Amount;
            delta[pay.To] += pay.Amount;
        }
        LastResult = new ScHandResult
        {
            Wins = _wins.ToList(),
            Payments = _payments.ToList(),
            Delta = delta,
            Hands = Players.Select(p => p.Hand.ToList()).ToArray(),
            Melds = Players.Select(p => p.Melds.ToList()).ToArray(),
            Missing = Players.Select(p => p.Missing).ToArray(),
            WallEmptied = wallEmptied,
        };
        Array.Clear(Ready);
        Phase = ScPhase.HandOver;
        NewPhase();
    }

    void SettleDrawnHand()
    {
        var active = Enumerable.Range(0, Seats).Where(s => Players[s].Active).ToList();
        if (active.Count < 2) return;
        int cap = ScScoring.Points(Settings.MaxFan);
        var pig = new bool[Seats];
        var waiting = new int[Seats];   // points a ready player could have won; 0 if not ready
        foreach (var s in active)
        {
            var p = Players[s];
            pig[s] = ScScoring.HoldsSuit(p.Hand, p.Missing);
            if (pig[s]) continue;
            var best = ScScoring.BestWaitingScore(Tiles.ToCounts(p.Hand), p.Melds, p.Missing, Settings.MaxFan);
            if (best is not null) waiting[s] = best.Points;
        }
        foreach (var s in active.Where(s => pig[s]))
        {
            AddLog(new(ScLogKind.FlowerPig, s));
            foreach (var other in active.Where(o => !pig[o])) Pay(ScPayKind.FlowerPig, s, other, cap);
        }
        foreach (var s in active.Where(s => !pig[s] && waiting[s] == 0))
        {
            AddLog(new(ScLogKind.NotReady, s));
            foreach (var other in active.Where(o => waiting[o] > 0)) Pay(ScPayKind.NotReady, s, other, waiting[other]);
        }
        var kongKinds = new[] { ScPayKind.ExposedKong, ScPayKind.AddKong, ScPayKind.ConcealedKong };
        foreach (var s in active.Where(s => waiting[s] == 0))
            foreach (var pay in _payments.Where(x => x.To == s && kongKinds.Contains(x.Kind)).ToList())
                Pay(ScPayKind.KongRefund, s, pay.From, pay.Amount);
    }

    void NextHand()
    {
        if (_nextDealer >= 0) Dealer = _nextDealer;
        if (HandNumber >= Settings.Hands)
        {
            Phase = ScPhase.MatchOver;
            AddLog(new(ScLogKind.MatchOver));
            NewPhase();
            return;
        }
        StartHand();
    }

    /// <summary>The action taken when a player runs out of time (or is away).</summary>
    public ScAction AutoAction(int seat)
    {
        switch (Phase)
        {
            case ScPhase.ChooseMissing:
                return new ScAction(ScActionType.ChooseMissing, SuggestMissing(Players[seat].Hand));
            case ScPhase.Turn when seat == CurrentSeat:
                var opts = GetTurnOptions(seat)!;
                if (opts.CanSelfDraw) return new ScAction(ScActionType.SelfDrawWin);
                int tile = DrawnTile is int d && opts.Discardable.Contains(d) ? d : opts.Discardable[^1];
                return new ScAction(ScActionType.Discard, tile);
            case ScPhase.Claim or ScPhase.RobKong:
                var c = GetClaimOptions(seat);
                return c is { Win: true } ? new ScAction(ScActionType.Win) : new ScAction(ScActionType.Pass);
            default:
                return new ScAction(ScActionType.Ready);
        }
    }

    void ClearClaims()
    {
        Array.Clear(_claimOptions);
        Array.Clear(_claimResponses);
    }

    void AddLog(ScLogEntry entry)
    {
        _log.Add(entry);
        if (_log.Count > 40) _log.RemoveAt(0);
    }

    /// <summary>Marks a new phase or a new seat to act, which restarts the room's timers.</summary>
    void NewPhase() => PhaseVersion++;
}
