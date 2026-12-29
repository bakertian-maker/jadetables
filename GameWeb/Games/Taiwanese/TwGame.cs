using System.Security.Cryptography;
using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Taiwanese;

/// <summary>The eight flowers follow the ordinary tiles: 34-37 spring to winter, 38-41 plum, orchid, chrysanthemum, bamboo.</summary>
public static class TwTiles
{
    public const int FirstFlower = Tiles.KindCount, FlowerCount = 8;

    public static bool IsFlower(int k) => k >= FirstFlower;
    /// <summary>The seat wind (0 East … 3 North) a flower belongs to.</summary>
    public static int FlowerSeat(int k) => (k - FirstFlower) % 4;
    /// <summary>0 for the four seasons, 1 for the four plants.</summary>
    public static int FlowerSet(int k) => (k - FirstFlower) / 4;

    public static readonly string[] FlowerNames = ["Spring", "Summer", "Autumn", "Winter", "Plum", "Orchid", "Chrysanthemum", "Bamboo flower"];
    public static string FlowerName(int k) => FlowerNames[k - FirstFlower];
    public static string FlowerChinese(int k) => "春夏秋冬梅蘭菊竹"[k - FirstFlower].ToString();
}

public sealed class TwSettings
{
    /// <summary>Number of prevailing-wind rounds: 1 = East round only, 4 = full game.</summary>
    public int Rounds { get; set; } = 1;
}

public enum TwLogKind { HandStart, Flower, ConcealedKong, AddKong, Pung, Kong, Chow, SelfDrawWin, DiscardWin, FlowerWin, WallEmpty, MatchOver }

/// <summary>A game event, kept as data so each viewer can read it in their own language.</summary>
public readonly record struct TwLogEntry(TwLogKind Kind, int Seat = -1, int Other = -1, int Tile = -1, int Value = 0);

public sealed class TwPlayer
{
    public List<int> Hand { get; } = [];
    public List<Meld> Melds { get; } = [];
    public List<DiscardTile> Discards { get; } = [];
    public List<int> Flowers { get; } = [];
    public int Score { get; set; }
}

public sealed class TwTurnOptions
{
    public bool CanSelfDraw { get; init; }
    public TwScore? SelfDrawScore { get; init; }
    public IReadOnlyList<int> ConcealedKongs { get; init; } = [];
    public IReadOnlyList<int> AddKongs { get; init; } = [];
}

public sealed class TwClaimOptions
{
    public int Tile { get; init; }
    public int FromSeat { get; init; }
    public bool Win { get; init; }
    public TwScore? WinScore { get; init; }
    public bool Pung { get; init; }
    public bool Kong { get; init; }
    public IReadOnlyList<int> Chows { get; init; } = [];
    public bool Any => Win || Pung || Kong || Chows.Count > 0;
}

public sealed class TwHandResult
{
    public int Winner { get; init; } = -1;
    public int WinTile { get; init; } = -1;
    public bool SelfDrawn { get; init; }
    /// <summary>Won with seven or eight flowers, whatever was in the hand.</summary>
    public bool ByFlowers { get; init; }
    /// <summary>Who pays alone: the discarder, the player adding a robbed kong or the holder of the eighth flower.</summary>
    public int Discarder { get; init; } = -1;
    public TwScore? Score { get; init; }
    public int Dealer { get; init; }
    public int Streak { get; init; }
    /// <summary>The dealer's extra tai, if any payment in this hand included it.</summary>
    public int DealerTai { get; init; }
    public int[] Delta { get; init; } = new int[4];
    public List<int>[] Hands { get; init; } = [];
    public List<Meld>[] Melds { get; init; } = [];
    public bool IsDraw => Winner < 0;
}

/// <summary>
/// Taiwanese (sixteen-tile) mahjong rules engine for four seats. Purely logical: no timers, no I/O.
/// Seats are fixed 0..3; play moves 0 → 1 → 2 → 3 (counter-clockwise at the table). Flowers never stay
/// in the hand: they are laid out and replaced from the back of the wall as they arrive.
/// </summary>
public sealed class TwGame
{
    /// <summary>Tiles in a waiting hand, sets in a complete one.</summary>
    public const int HandSize = 16, SetCount = 5;
    /// <summary>The last eight stacks are never drawn (鐵八墩): the hand is a draw when only they are left.</summary>
    public const int Reserve = 16;
    /// <summary>Points for any win (底); each tai adds one.</summary>
    public const int BasePoints = 3;

    readonly Random? _rng;
    readonly List<int> _wall = [];
    readonly TwClaimOptions?[] _claimOptions = new TwClaimOptions?[4];
    readonly MjAction?[] _claimResponses = new MjAction?[4];
    readonly List<TwLogEntry> _log = [];
    bool _justDrew;
    bool _drewReplacement;
    bool _noClaimsYet;
    int _kongSeat = -1;
    int _kongTile = -1;

    public TwGame(TwSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng;
        for (int i = 0; i < 4; i++) Players[i] = new TwPlayer();
    }

    public TwSettings Settings { get; }
    public TwPlayer[] Players { get; } = new TwPlayer[4];
    public MjPhase Phase { get; private set; } = MjPhase.NotStarted;
    public int Dealer { get; private set; }
    public int PrevailingWind { get; private set; }
    public int HandNumber { get; private set; }
    public int CurrentSeat { get; private set; }
    public int? DrawnTile { get; private set; }
    public int LastDiscard { get; private set; } = -1;
    public int LastDiscarder { get; private set; } = -1;
    /// <summary>Tiles that can still be drawn.</summary>
    public int WallCount => Math.Max(0, _wall.Count - Reserve);
    /// <summary>How many times in a row the dealer has kept the deal (連莊).</summary>
    public int Streak { get; private set; }
    /// <summary>Extra tai paid between the dealer and everyone else: 1, and 2 more for each repeat.</summary>
    public int DealerTai => 1 + 2 * Streak;
    public TwHandResult? LastResult { get; private set; }
    public bool[] Ready { get; } = new bool[4];
    public IReadOnlyList<TwLogEntry> Log => _log;
    /// <summary>Changes only when the phase or the seat to act changes (used for timers).</summary>
    public int PhaseVersion { get; private set; }

    public int SeatWind(int seat) => (seat - Dealer + 4) % 4;

    public TwClaimOptions? GetClaimOptions(int seat) =>
        Phase is MjPhase.Claim or MjPhase.RobKong && _claimResponses[seat] is null ? _claimOptions[seat] : null;

    public bool HasResponded(int seat) => _claimResponses[seat] is not null;

    /// <summary>Seats that still owe a response in the current claim window.</summary>
    public IEnumerable<int> PendingClaimSeats()
    {
        if (Phase is not (MjPhase.Claim or MjPhase.RobKong)) yield break;
        for (int s = 0; s < 4; s++)
            if (_claimOptions[s] is not null && _claimResponses[s] is null) yield return s;
    }

    public void StartMatch()
    {
        foreach (var p in Players) p.Score = 0;
        Dealer = 0;
        PrevailingWind = 0;
        HandNumber = 0;
        Streak = 0;
        _log.Clear();
        StartHand();
    }

    void StartHand()
    {
        HandNumber++;
        _wall.Clear();
        for (int k = 0; k < Tiles.KindCount; k++)
            for (int n = 0; n < 4; n++) _wall.Add(k);
        for (int f = 0; f < TwTiles.FlowerCount; f++) _wall.Add(TwTiles.FirstFlower + f);
        if (_rng is null) RandomNumberGenerator.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_wall));
        else
            for (int i = _wall.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (_wall[i], _wall[j]) = (_wall[j], _wall[i]);
            }

        foreach (var p in Players)
        {
            p.Hand.Clear(); p.Melds.Clear(); p.Discards.Clear(); p.Flowers.Clear();
        }
        for (int round = 0; round < HandSize; round++)
            for (int i = 0; i < 4; i++)
            {
                Players[(Dealer + i) % 4].Hand.Add(_wall[0]);
                _wall.RemoveAt(0);
            }
        BeginHand();
    }

    /// <summary>Test hook: starts a hand with fixed 16-tile hands; the dealer draws wall[0] first. The last 16 tiles of the wall are never drawn.</summary>
    internal void StartWithTiles(List<int>[] hands, List<int> wall, int dealer = 0, int streak = 0)
    {
        Dealer = dealer;
        Streak = streak;
        HandNumber++;
        _wall.Clear();
        _wall.AddRange(wall);
        for (int s = 0; s < 4; s++)
        {
            Players[s].Hand.Clear(); Players[s].Melds.Clear(); Players[s].Discards.Clear(); Players[s].Flowers.Clear();
            Players[s].Hand.AddRange(hands[s]);
        }
        BeginHand();
    }

    void BeginHand()
    {
        LastResult = null;
        LastDiscard = -1;
        LastDiscarder = -1;
        Array.Clear(Ready);
        ClearClaims();
        _noClaimsYet = true;
        AddLog(new(TwLogKind.HandStart, Dealer, Other: PrevailingWind, Value: HandNumber));
        if (!ReplaceDealtFlowers()) return;
        Draw(Dealer, false);
    }

    /// <summary>Lays out the flowers dealt, dealer first; false if that already ended the hand.</summary>
    bool ReplaceDealtFlowers()
    {
        for (int i = 0; i < 4; i++)
        {
            int seat = (Dealer + i) % 4;
            var hand = Players[seat].Hand;
            for (int n = 0; n < hand.Count; n++)
                while (TwTiles.IsFlower(hand[n]))
                {
                    int f = hand[n];
                    hand[n] = TakeFromBack();
                    if (LayFlower(seat, f)) return false;
                }
            hand.Sort();
        }
        return true;
    }

    int TakeFromBack()
    {
        int t = _wall[^1];
        _wall.RemoveAt(_wall.Count - 1);
        return t;
    }

    /// <summary>Puts a flower on the table; true if it ends the hand (seven or eight flowers).</summary>
    bool LayFlower(int seat, int flower)
    {
        Players[seat].Flowers.Add(flower);
        Players[seat].Flowers.Sort();
        AddLog(new(TwLogKind.Flower, seat, Tile: flower));
        if (Players[seat].Flowers.Count == TwTiles.FlowerCount)
        {
            FinishFlowers(seat, flower, -1);
            return true;
        }
        // Seven with one player and the last with another: the seven take it, whoever drew last.
        if (Players.Sum(p => p.Flowers.Count) < TwTiles.FlowerCount) return false;
        int seven = Array.FindIndex(Players, p => p.Flowers.Count == TwTiles.FlowerCount - 1);
        if (seven < 0) return false;
        int holder = Array.FindIndex(Players, p => p.Flowers.Count == 1);
        FinishFlowers(seven, Players[holder].Flowers[0], holder);
        return true;
    }

    void FinishFlowers(int seat, int flower, int from)
    {
        foreach (var p in Players) p.Hand.RemoveAll(TwTiles.IsFlower);
        foreach (var p in Players) p.Hand.Sort();
        CurrentSeat = seat;
        var item = from < 0 ? TwScoring.T.EightFlowers : TwScoring.T.SevenFlowers;
        FinishWin(seat, flower, new TwScore([item], item.Tai), selfDrawn: from < 0, discarder: from, flowers: true);
    }

    void Draw(int seat, bool replacement)
    {
        if (WallCount == 0)
        {
            EndInDraw();
            return;
        }
        int t;
        if (replacement) t = TakeFromBack();
        else { t = _wall[0]; _wall.RemoveAt(0); }
        while (TwTiles.IsFlower(t))
        {
            CurrentSeat = seat;
            if (LayFlower(seat, t)) return;
            if (WallCount == 0)
            {
                EndInDraw();
                return;
            }
            t = TakeFromBack();
            replacement = true;
        }
        var hand = Players[seat].Hand;
        hand.Add(t);
        hand.Sort();
        DrawnTile = t;
        _justDrew = true;
        _drewReplacement = replacement;
        CurrentSeat = seat;
        Phase = MjPhase.Turn;
        NewPhase();
    }

    public TwTurnOptions? GetTurnOptions(int seat)
    {
        if (Phase != MjPhase.Turn || seat != CurrentSeat) return null;
        var p = Players[seat];
        TwScore? score = null;
        if (_justDrew && DrawnTile is int dt)
        {
            var s = EvaluateWin(seat, Tiles.ToCounts(p.Hand), dt, selfDrawn: true, robbing: false);
            score = s;
        }
        var concealed = new List<int>();
        var add = new List<int>();
        if (WallCount > 0)
        {
            var counts = Tiles.ToCounts(p.Hand);
            for (int k = 0; k < Tiles.KindCount; k++) if (counts[k] == 4) concealed.Add(k);
            foreach (var m in p.Melds)
                if (m.Type == MeldType.Pung && counts[m.Tile] > 0) add.Add(m.Tile);
        }
        return new TwTurnOptions { CanSelfDraw = score is not null, SelfDrawScore = score, ConcealedKongs = concealed, AddKongs = add };
    }

    /// <summary>What a player's ready hand is waiting for, from what that player can see.</summary>
    public MjWaits WaitsOf(int seat)
    {
        var p = Players[seat];
        return new MjWaits(p.Hand, p.Melds, MjWaits.OnTable(Players.Select(x => (x.Discards.AsEnumerable(), x.Melds.AsEnumerable()))),
            counts => HandAnalyzer.Shanten(counts, p.Melds.Count, SetCount),
            (_, _) => MjWaitWin.Any);
    }

    TwScore? EvaluateWin(int seat, int[] counts, int winTile, bool selfDrawn, bool robbing)
    {
        var p = Players[seat];
        bool first = _noClaimsYet && p.Discards.Count == 0 && !robbing;
        return TwScoring.Evaluate(new TwWinContext
        {
            Concealed = counts,
            Melds = p.Melds,
            Flowers = p.Flowers,
            WinTile = winTile,
            SelfDrawn = selfDrawn,
            SeatWind = SeatWind(seat),
            PrevailingWind = PrevailingWind,
            LastTile = WallCount == 0 && !robbing,
            Replacement = selfDrawn && _drewReplacement,
            RobbingKong = robbing,
            Blessing = !first ? TwBlessing.None
                : seat == Dealer ? (selfDrawn ? TwBlessing.Heaven : TwBlessing.None)
                : selfDrawn ? TwBlessing.Earth : TwBlessing.Man,
        });
    }

    /// <summary>Applies an action; returns false (and changes nothing) if it is not legal now.</summary>
    public bool Apply(int seat, MjAction a)
    {
        if (seat is < 0 or > 3) return false;
        switch (Phase)
        {
            case MjPhase.Turn when seat == CurrentSeat:
                return ApplyTurn(seat, a);
            case MjPhase.Claim or MjPhase.RobKong:
                return ApplyClaim(seat, a);
            case MjPhase.HandOver when a.Type == MjActionType.Ready:
                if (Ready[seat]) return false;
                Ready[seat] = true;
                if (Ready.All(r => r)) NextHand();
                return true;
            default:
                return false;
        }
    }

    bool ApplyTurn(int seat, MjAction a)
    {
        var p = Players[seat];
        switch (a.Type)
        {
            case MjActionType.Discard:
            {
                if (!p.Hand.Remove(a.Tile)) return false;
                p.Discards.Add(new DiscardTile(a.Tile));
                LastDiscard = a.Tile;
                LastDiscarder = seat;
                _justDrew = false;
                _drewReplacement = false;
                DrawnTile = null;
                OpenClaimWindow(seat, a.Tile);
                return true;
            }
            case MjActionType.SelfDrawWin:
            {
                var opts = GetTurnOptions(seat);
                if (opts is not { CanSelfDraw: true } || DrawnTile is not int dt) return false;
                FinishWin(seat, dt, opts.SelfDrawScore!, selfDrawn: true, discarder: -1);
                return true;
            }
            case MjActionType.ConcealedKong:
            {
                var opts = GetTurnOptions(seat);
                if (opts is null || !opts.ConcealedKongs.Contains(a.Tile)) return false;
                p.Hand.RemoveAll(t => t == a.Tile);
                p.Melds.Add(new Meld(MeldType.Kong, a.Tile, Concealed: true));
                _noClaimsYet = false;
                AddLog(new(TwLogKind.ConcealedKong, seat));
                Draw(seat, true);
                return true;
            }
            case MjActionType.AddKong:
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
                for (int s = 0; s < 4; s++)
                {
                    if (s == seat) continue;
                    var counts = Tiles.ToCounts(Players[s].Hand);
                    counts[a.Tile]++;
                    var score = EvaluateWin(s, counts, a.Tile, selfDrawn: false, robbing: true);
                    if (score is not null)
                    {
                        _claimOptions[s] = new TwClaimOptions { Tile = a.Tile, FromSeat = seat, Win = true, WinScore = score };
                        anyRob = true;
                    }
                }
                if (anyRob)
                {
                    Phase = MjPhase.RobKong;
                    NewPhase();
                }
                else CompleteAddKong();
                return true;
            }
            default:
                return false;
        }
    }

    void CompleteAddKong()
    {
        var p = Players[_kongSeat];
        int idx = p.Melds.FindIndex(m => m.Type == MeldType.Pung && m.Tile == _kongTile);
        var old = p.Melds[idx];
        p.Melds[idx] = old with { Type = MeldType.Kong };
        _noClaimsYet = false;
        AddLog(new(TwLogKind.AddKong, _kongSeat, Tile: _kongTile));
        int seat = _kongSeat;
        _kongSeat = -1;
        _kongTile = -1;
        ClearClaims();
        Draw(seat, true);
    }

    void OpenClaimWindow(int discarder, int tile)
    {
        ClearClaims();
        bool any = false;
        for (int s = 0; s < 4; s++)
        {
            if (s == discarder) continue;
            var o = ComputeClaim(s, tile, discarder);
            if (o.Any)
            {
                _claimOptions[s] = o;
                any = true;
            }
        }
        if (any)
        {
            Phase = MjPhase.Claim;
            CurrentSeat = discarder;
            NewPhase();
        }
        else Draw((discarder + 1) % 4, false);
    }

    TwClaimOptions ComputeClaim(int seat, int tile, int discarder)
    {
        var hand = Players[seat].Hand;
        var counts = Tiles.ToCounts(hand);
        counts[tile]++;
        var score = EvaluateWin(seat, counts, tile, selfDrawn: false, robbing: false);
        counts[tile]--;
        bool win = score is not null;
        bool wallLeft = WallCount > 0;
        var chows = new List<int>();
        if (wallLeft && seat == (discarder + 1) % 4 && Tiles.IsSuited(tile))
        {
            int r = tile % 9;
            for (int start = tile - 2; start <= tile; start++)
            {
                int sr = r - (tile - start);
                if (sr < 0 || sr > 6) continue;
                bool ok = true;
                for (int k = start; k < start + 3; k++)
                    if (k != tile && counts[k] == 0) ok = false;
                if (ok) chows.Add(start);
            }
        }
        return new TwClaimOptions
        {
            Tile = tile,
            FromSeat = discarder,
            Win = win,
            WinScore = win ? score : null,
            Pung = wallLeft && counts[tile] >= 2,
            Kong = wallLeft && counts[tile] >= 3,
            Chows = chows,
        };
    }

    bool ApplyClaim(int seat, MjAction a)
    {
        var o = _claimOptions[seat];
        if (o is null || _claimResponses[seat] is not null) return false;
        bool ok = a.Type switch
        {
            MjActionType.Pass => true,
            MjActionType.Win => o.Win,
            MjActionType.Pung => o.Pung && Phase == MjPhase.Claim,
            MjActionType.Kong => o.Kong && Phase == MjPhase.Claim,
            MjActionType.Chow => o.Chows.Contains(a.Tile) && Phase == MjPhase.Claim,
            _ => false,
        };
        if (!ok) return false;
        _claimResponses[seat] = a;
        if (!PendingClaimSeats().Any()) ResolveClaims();
        return true;
    }

    void ResolveClaims()
    {
        if (Phase == MjPhase.RobKong)
        {
            for (int i = 1; i <= 3; i++)
            {
                int s = (_kongSeat + i) % 4;
                if (_claimResponses[s] is { Type: MjActionType.Win })
                {
                    int tile = _kongTile;
                    var score = _claimOptions[s]!.WinScore!;
                    Players[s].Hand.Add(tile);
                    Players[s].Hand.Sort();
                    FinishWin(s, tile, score, selfDrawn: false, discarder: _kongSeat);
                    return;
                }
            }
            CompleteAddKong();
            return;
        }

        int discarder = LastDiscarder;
        int t = LastDiscard;
        var discards = Players[discarder].Discards;

        // Win has priority; the first winner after the discarder takes it (head bump).
        for (int i = 1; i <= 3; i++)
        {
            int s = (discarder + i) % 4;
            if (_claimResponses[s] is { Type: MjActionType.Win })
            {
                discards[^1].Claimed = true;
                var score = _claimOptions[s]!.WinScore!;
                Players[s].Hand.Add(t);
                Players[s].Hand.Sort();
                FinishWin(s, t, score, selfDrawn: false, discarder: discarder);
                return;
            }
        }
        for (int i = 1; i <= 3; i++)
        {
            int s = (discarder + i) % 4;
            if (_claimResponses[s] is { Type: MjActionType.Kong or MjActionType.Pung } r)
            {
                discards[^1].Claimed = true;
                var hand = Players[s].Hand;
                int take = r.Type == MjActionType.Kong ? 3 : 2;
                for (int n = 0; n < take; n++) hand.Remove(t);
                var type = r.Type == MjActionType.Kong ? MeldType.Kong : MeldType.Pung;
                Players[s].Melds.Add(new Meld(type, t, false, t, discarder));
                _noClaimsYet = false;
                AddLog(new(type == MeldType.Kong ? TwLogKind.Kong : TwLogKind.Pung, s, discarder, t));
                ClearClaims();
                if (type == MeldType.Kong) Draw(s, true);
                else StartClaimedTurn(s);
                return;
            }
        }
        int next = (discarder + 1) % 4;
        if (_claimResponses[next] is { Type: MjActionType.Chow } chow)
        {
            discards[^1].Claimed = true;
            var hand = Players[next].Hand;
            for (int k = chow.Tile; k < chow.Tile + 3; k++)
                if (k != t) hand.Remove(k);
            Players[next].Melds.Add(new Meld(MeldType.Chow, chow.Tile, false, t, discarder));
            _noClaimsYet = false;
            AddLog(new(TwLogKind.Chow, next, discarder, t));
            ClearClaims();
            StartClaimedTurn(next);
            return;
        }
        ClearClaims();
        Draw(next, false);
    }

    void StartClaimedTurn(int seat)
    {
        CurrentSeat = seat;
        Phase = MjPhase.Turn;
        DrawnTile = null;
        _justDrew = false;
        _drewReplacement = false;
        NewPhase();
    }

    void FinishWin(int seat, int tile, TwScore score, bool selfDrawn, int discarder, bool flowers = false)
    {
        // The dealer pays and collects their extra tai; between two other players it doesn't count.
        int Points(int payer) => BasePoints + score.Total + (seat == Dealer || payer == Dealer ? DealerTai : 0);
        var delta = new int[4];
        if (selfDrawn)
        {
            for (int s = 0; s < 4; s++)
                if (s != seat) { delta[s] -= Points(s); delta[seat] += Points(s); }
        }
        else
        {
            delta[discarder] -= Points(discarder);
            delta[seat] += Points(discarder);
        }
        for (int s = 0; s < 4; s++) Players[s].Score += delta[s];

        LastResult = new TwHandResult
        {
            Winner = seat,
            WinTile = tile,
            SelfDrawn = selfDrawn,
            Discarder = discarder,
            Score = score,
            ByFlowers = flowers,
            Dealer = Dealer,
            DealerTai = seat == Dealer || selfDrawn || discarder == Dealer ? DealerTai : 0,
            Streak = Streak,
            Delta = delta,
            Hands = Players.Select(p => p.Hand.ToList()).ToArray(),
            Melds = Players.Select(p => p.Melds.ToList()).ToArray(),
        };
        AddLog(new(flowers ? TwLogKind.FlowerWin : selfDrawn ? TwLogKind.SelfDrawWin : TwLogKind.DiscardWin, seat, discarder, tile, score.Total));
        EnterHandOver();
    }

    void EndInDraw()
    {
        LastResult = new TwHandResult
        {
            Dealer = Dealer,
            Streak = Streak,
            Hands = Players.Select(p => p.Hand.ToList()).ToArray(),
            Melds = Players.Select(p => p.Melds.ToList()).ToArray(),
        };
        AddLog(new(TwLogKind.WallEmpty));
        EnterHandOver();
    }

    void EnterHandOver()
    {
        ClearClaims();
        DrawnTile = null;
        _justDrew = false;
        Array.Clear(Ready);
        Phase = MjPhase.HandOver;
        NewPhase();
    }

    void NextHand()
    {
        var r = LastResult!;
        bool dealerKeeps = r.IsDraw || r.Winner == Dealer;
        if (dealerKeeps) Streak++;
        else
        {
            Streak = 0;
            Dealer = (Dealer + 1) % 4;
            if (Dealer == 0) PrevailingWind++;
        }
        // Safety cap so endless dealer repeats still finish the match.
        if (PrevailingWind >= Settings.Rounds || HandNumber >= Settings.Rounds * 12)
        {
            Phase = MjPhase.MatchOver;
            AddLog(new(TwLogKind.MatchOver));
            NewPhase();
            return;
        }
        StartHand();
    }

    /// <summary>The action taken when a player runs out of time (or is away).</summary>
    public MjAction AutoAction(int seat)
    {
        switch (Phase)
        {
            case MjPhase.Turn when seat == CurrentSeat:
                var opts = GetTurnOptions(seat)!;
                if (opts.CanSelfDraw) return new MjAction(MjActionType.SelfDrawWin);
                return new MjAction(MjActionType.Discard, DrawnTile ?? Players[seat].Hand[^1]);
            case MjPhase.Claim or MjPhase.RobKong:
                var c = GetClaimOptions(seat);
                return c is { Win: true } ? new MjAction(MjActionType.Win) : new MjAction(MjActionType.Pass);
            default:
                return new MjAction(MjActionType.Ready);
        }
    }

    void ClearClaims()
    {
        Array.Clear(_claimOptions);
        Array.Clear(_claimResponses);
    }

    void AddLog(TwLogEntry entry)
    {
        _log.Add(entry);
        if (_log.Count > 40) _log.RemoveAt(0);
    }

    /// <summary>Marks a new phase or a new seat to act, which restarts the room's timers.</summary>
    void NewPhase() => PhaseVersion++;
}
