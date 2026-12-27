using System.Security.Cryptography;
using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Riichi;

public sealed class RcSettings
{
    /// <summary>1 = East round only (東風戦), 2 = East and South (半荘戦).</summary>
    public int Rounds { get; set; } = 1;
    public bool RedFives { get; set; } = true;
    public const int StartPoints = 25000;
}

public enum RcActionType { Discard, Riichi, Tsumo, ConcealedKong, AddKong, NineTerminals, Ron, Pon, Kong, Chi, Pass, Ready }

/// <summary>A player action. Discard and Riichi name a tile id; kans name a kind; Chi names the lowest kind of the run.</summary>
public readonly record struct RcAction(RcActionType Type, int Tile = -1);

public sealed class RcDiscard(int tile, bool riichi, bool tsumogiri)
{
    public int Tile { get; } = tile;
    /// <summary>Turned sideways: the tile that declared riichi.</summary>
    public bool Riichi { get; } = riichi;
    /// <summary>The tile just drawn, discarded straight away.</summary>
    public bool Tsumogiri { get; } = tsumogiri;
    public bool Claimed { get; set; }
}

public sealed class RcPlayer
{
    public List<int> Hand { get; } = [];
    public List<RcMeld> Melds { get; } = [];
    public List<RcDiscard> Discards { get; } = [];
    public int Score { get; set; }
    public bool Riichi { get; set; }
    public bool DoubleRiichi { get; set; }
    /// <summary>Riichi was declared within the last go-round with no call since: a win now adds ippatsu.</summary>
    public bool Ippatsu { get; set; }
    /// <summary>Passed a winning tile since their own last discard (同巡振聴).</summary>
    public bool TempFuriten { get; set; }
    /// <summary>Passed a winning tile after declaring riichi: furiten for the rest of the hand.</summary>
    public bool RiichiFuriten { get; set; }
    /// <summary>Kinds that can't be discarded right after a call (喰い替え).</summary>
    public HashSet<int> Forbidden { get; } = [];
    public bool IsClosed => Melds.All(m => m.Concealed);
}

public sealed class RcTurnOptions
{
    public bool CanTsumo { get; init; }
    public RcScore? TsumoScore { get; init; }
    public IReadOnlyList<int> ConcealedKongs { get; init; } = [];
    public IReadOnlyList<int> AddKongs { get; init; } = [];
    /// <summary>Tiles (ids) that can be discarded to declare riichi; empty if riichi isn't possible.</summary>
    public IReadOnlyList<int> RiichiDiscards { get; init; } = [];
    /// <summary>Nine different terminals and honours on the first draw: the hand may be abandoned.</summary>
    public bool CanAbandon { get; init; }
    /// <summary>In riichi: only the tile just drawn can be discarded.</summary>
    public bool MustDiscardDrawn { get; init; }
    public IReadOnlyCollection<int> Forbidden { get; init; } = [];
}

public sealed class RcClaimOptions
{
    public int Tile { get; init; }
    public int FromSeat { get; init; }
    public bool Ron { get; init; }
    public RcScore? RonScore { get; init; }
    public bool Pon { get; init; }
    public bool Kong { get; init; }
    /// <summary>Lowest kind of each run that can be called.</summary>
    public IReadOnlyList<int> Chis { get; init; } = [];
    public bool Any => Ron || Pon || Kong || Chis.Count > 0;
}

public sealed record RcWin(int Winner, int WinTile, bool SelfDrawn, int Discarder, RcScore Score, int Points);

public enum RcDrawKind { None, Exhaustive, NineTerminals, FourWinds, FourRiichi, FourKongs }

public sealed class RcHandResult
{
    public IReadOnlyList<RcWin> Wins { get; init; } = [];
    public RcDrawKind Draw { get; init; }
    /// <summary>At an exhaustive draw: who was ready.</summary>
    public bool[] Tenpai { get; init; } = new bool[4];
    public int[] Delta { get; init; } = new int[4];
    public int Dealer { get; init; }
    public int Honba { get; init; }
    public int RiichiSticks { get; init; }
    public IReadOnlyList<int> DoraIndicators { get; init; } = [];
    /// <summary>Shown when a player in riichi won.</summary>
    public IReadOnlyList<int> UraIndicators { get; init; } = [];
    public List<int>[] Hands { get; init; } = [];
    public bool IsDraw => Wins.Count == 0;
}

public enum RcLogKind { HandStart, Riichi, Chi, Pon, Kong, ConcealedKong, AddKong, Tsumo, Ron, Exhaustive, Abortive, MatchOver }

public readonly record struct RcLogEntry(RcLogKind Kind, int Seat = -1, int Other = -1, int Tile = -1, int Value = 0);

/// <summary>
/// Four-player Riichi mahjong, as played on most online tables. Purely logical: no timers or I/O.
/// Seats are fixed 0..3; play moves 0 → 1 → 2 → 3. Each hand:
/// <list type="bullet">
/// <item>The last 14 tiles are the dead wall: replacement tiles for kans and the dora indicators. Each kan
/// shows another indicator at once and the live wall gives up a tile to keep the dead wall at 14.</item>
/// <item>A win needs a yaku. Riichi (concealed, ready, 1,000 points, four or more tiles left) is one.</item>
/// <item>Furiten: no win on a discard while any winning tile is in your own discards, after passing a
/// winning tile until your next discard, or for the rest of the hand if you passed one in riichi.</item>
/// <item>Several players can win on one discard; honba and riichi sticks go to the first after the discarder.</item>
/// <item>At an exhaustive draw, players not ready pay 3,000 between them to those who are.</item>
/// <item>Abortive draws: nine terminals on the first draw (by choice), four of the same wind as the first
/// four discards, riichi by all four players, and four kans by more than one player.</item>
/// </list>
/// </summary>
public sealed class RcGame
{
    public const int DeadWall = 14;
    public const int MaxKongs = 4;

    readonly Random? _rng;
    readonly List<int> _live = [];
    readonly List<int> _dead = [];
    readonly RcClaimOptions?[] _claimOptions = new RcClaimOptions?[4];
    readonly RcAction?[] _claimResponses = new RcAction?[4];
    readonly bool[] _passedWin = new bool[4];
    readonly List<RcLogEntry> _log = [];
    readonly List<int> _kongSeats = [];
    bool _justDrew;
    bool _rinshan;
    bool _noCallsYet;
    bool _riichiPending;
    int _kongSeat = -1;
    int _kongKind = -1;

    public RcGame(RcSettings settings, Random? rng = null)
    {
        Settings = settings;
        _rng = rng;
        for (int i = 0; i < 4; i++) Players[i] = new RcPlayer();
    }

    public RcSettings Settings { get; }
    public RcPlayer[] Players { get; } = new RcPlayer[4];
    public MjPhase Phase { get; private set; } = MjPhase.NotStarted;
    public int Dealer { get; private set; }
    /// <summary>0 East round, 1 South round.</summary>
    public int RoundWind { get; private set; }
    public int HandNumber { get; private set; }
    public int Honba { get; private set; }
    public int RiichiSticks { get; private set; }
    public int CurrentSeat { get; private set; }
    public int? DrawnTile { get; private set; }
    public int LastDiscard { get; private set; } = -1;
    public int LastDiscarder { get; private set; } = -1;
    public int WallCount => _live.Count;
    public int KongCount => _kongSeats.Count;
    public IReadOnlyList<int> DoraIndicators => Enumerable.Range(0, 1 + KongCount).Select(i => _dead[4 + 2 * i]).ToList();
    IReadOnlyList<int> UraIndicators => Enumerable.Range(0, 1 + KongCount).Select(i => _dead[5 + 2 * i]).ToList();
    public RcHandResult? LastResult { get; private set; }
    public bool[] Ready { get; } = new bool[4];
    public IReadOnlyList<RcLogEntry> Log => _log;
    public int PhaseVersion { get; private set; }

    public int SeatWind(int seat) => (seat - Dealer + 4) % 4;

    public RcClaimOptions? GetClaimOptions(int seat) =>
        Phase is MjPhase.Claim or MjPhase.RobKong && _claimResponses[seat] is null ? _claimOptions[seat] : null;

    public bool HasResponded(int seat) => _claimResponses[seat] is not null;

    public IEnumerable<int> PendingClaimSeats()
    {
        if (Phase is not (MjPhase.Claim or MjPhase.RobKong)) yield break;
        for (int s = 0; s < 4; s++)
            if (_claimOptions[s] is not null && _claimResponses[s] is null) yield return s;
    }

    /// <summary>The kinds a player's 13-tile hand waits on (empty if not ready).</summary>
    public List<int> Waits(int seat) => RcHand.Waits(RcTiles.KindCounts(Players[seat].Hand), Players[seat].Melds);

    /// <summary>Furiten for a win on a discard: a winning tile in their own discards, or a winning tile passed.</summary>
    public bool IsFuriten(int seat)
    {
        var p = Players[seat];
        if (p.TempFuriten || p.RiichiFuriten) return true;
        var waits = Waits(seat);
        return p.Discards.Any(d => waits.Contains(RcTiles.Kind(d.Tile)));
    }

    // ------------------------------------------------------------------ dealing

    public void StartMatch()
    {
        foreach (var p in Players) p.Score = RcSettings.StartPoints;
        Dealer = 0;
        RoundWind = 0;
        HandNumber = 0;
        Honba = 0;
        RiichiSticks = 0;
        _log.Clear();
        StartHand();
    }

    void StartHand()
    {
        var tiles = Enumerable.Range(0, RcTiles.Count).ToList();
        if (_rng is null) RandomNumberGenerator.Shuffle(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(tiles));
        else
            for (int i = tiles.Count - 1; i > 0; i--)
            {
                int j = _rng.Next(i + 1);
                (tiles[i], tiles[j]) = (tiles[j], tiles[i]);
            }
        var hands = new List<int>[4];
        for (int s = 0; s < 4; s++) hands[(Dealer + s) % 4] = tiles.GetRange(s * 13, 13);
        StartWithTiles(hands, tiles.GetRange(52, tiles.Count - 52 - DeadWall), tiles.GetRange(tiles.Count - DeadWall, DeadWall), Dealer);
    }

    /// <summary>
    /// Test hook: a hand with fixed tiles. The dealer draws live[0] first. dead[0..3] are kan replacement
    /// tiles; dead[4], dead[6] … the dora indicators; dead[5], dead[7] … the ura indicators.
    /// </summary>
    internal void StartWithTiles(List<int>[] hands, List<int> live, List<int> dead, int dealer, int honba = -1, int sticks = -1)
    {
        Dealer = dealer;
        if (honba >= 0) Honba = honba;
        if (sticks >= 0) RiichiSticks = sticks;
        HandNumber++;
        _live.Clear(); _live.AddRange(live);
        _dead.Clear(); _dead.AddRange(dead);
        while (_dead.Count < DeadWall) _dead.Add(_dead.Count == 0 ? 0 : _dead[^1]);
        _kongSeats.Clear();
        for (int s = 0; s < 4; s++)
        {
            var p = Players[s];
            p.Hand.Clear(); p.Melds.Clear(); p.Discards.Clear(); p.Forbidden.Clear();
            p.Riichi = p.DoubleRiichi = p.Ippatsu = p.TempFuriten = p.RiichiFuriten = false;
            p.Hand.AddRange(hands[s]);
            p.Hand.Sort();
        }
        LastResult = null;
        LastDiscard = LastDiscarder = -1;
        Array.Clear(Ready);
        ClearClaims();
        _noCallsYet = true;
        _riichiPending = false;
        AddLog(new(RcLogKind.HandStart, Dealer, RoundWind, Value: Honba));
        Draw(Dealer, rinshan: false);
    }

    void Draw(int seat, bool rinshan)
    {
        int t;
        if (rinshan) t = _dead[KongCount - 1];
        else
        {
            if (_live.Count == 0) { ExhaustiveDraw(); return; }
            t = _live[0];
            _live.RemoveAt(0);
        }
        var p = Players[seat];
        p.Hand.Add(t);
        p.Hand.Sort();
        p.Forbidden.Clear();
        DrawnTile = t;
        _justDrew = true;
        _rinshan = rinshan;
        CurrentSeat = seat;
        Phase = MjPhase.Turn;
        NewPhase();
    }

    // ------------------------------------------------------------------ turn

    bool FirstTurn(int seat) => _noCallsYet && Players[seat].Discards.Count == 0;

    RcScore? EvaluateWin(int seat, int[] counts, int winTile, bool selfDrawn, bool chankan)
    {
        var p = Players[seat];
        var ids = p.Hand.Concat(p.Melds.SelectMany(m => m.Tiles)).ToList();
        if (!selfDrawn) ids.Add(winTile);
        bool first = FirstTurn(seat) && selfDrawn;
        return RcScoring.Evaluate(new RcWinContext
        {
            Concealed = counts,
            Melds = p.Melds,
            WinKind = RcTiles.Kind(winTile),
            SelfDrawn = selfDrawn,
            SeatWind = SeatWind(seat),
            RoundWind = RoundWind,
            Riichi = p.Riichi,
            DoubleRiichi = p.DoubleRiichi,
            Ippatsu = p.Riichi && p.Ippatsu,
            LastDraw = selfDrawn && _live.Count == 0 && !_rinshan,
            LastDiscard = !selfDrawn && !chankan && _live.Count == 0,
            Rinshan = selfDrawn && _rinshan,
            Chankan = chankan,
            Tenhou = first && seat == Dealer,
            Chiihou = first && seat != Dealer,
            Dora = DoraIndicators.Select(i => RcTiles.DoraFrom(RcTiles.Kind(i))).ToList(),
            UraDora = UraIndicators.Select(i => RcTiles.DoraFrom(RcTiles.Kind(i))).ToList(),
            RedFives = Settings.RedFives ? ids.Count(RcTiles.IsRed) : 0,
        });
    }

    public RcTurnOptions? GetTurnOptions(int seat)
    {
        if (Phase != MjPhase.Turn || seat != CurrentSeat) return null;
        var p = Players[seat];
        var counts = RcTiles.KindCounts(p.Hand);
        RcScore? tsumo = _justDrew && DrawnTile is int dt ? EvaluateWin(seat, counts, dt, selfDrawn: true, chankan: false) : null;

        var concealed = new List<int>();
        var add = new List<int>();
        if (_live.Count > 0 && KongCount < MaxKongs && _justDrew)
        {
            for (int k = 0; k < Tiles.KindCount; k++)
            {
                if (counts[k] != 4) continue;
                // In riichi: only with the tile just drawn, and only if the waits stay the same.
                if (p.Riichi && (DrawnTile is not int d || RcTiles.Kind(d) != k || !KongKeepsWaits(p, k))) continue;
                concealed.Add(k);
            }
            if (!p.Riichi)
                foreach (var m in p.Melds)
                    if (m.Type == MeldType.Pung && counts[m.Kind] > 0) add.Add(m.Kind);
        }

        var riichi = new List<int>();
        if (!p.Riichi && p.IsClosed && p.Score >= 1000 && _live.Count >= 4)
            foreach (var id in p.Hand.DistinctBy(RcTiles.Kind).ToList())
            {
                counts[RcTiles.Kind(id)]--;
                if (RcHand.Shanten(counts, p.Melds.Count) == 0) riichi.Add(id);
                counts[RcTiles.Kind(id)]++;
            }
        // Prefer offering a plain five over a red one as the riichi tile.
        riichi = riichi.Select(id => p.Hand.Where(h => RcTiles.Kind(h) == RcTiles.Kind(id)).OrderBy(RcTiles.IsRed).First()).ToList();

        bool abandon = _justDrew && FirstTurn(seat)
            && Enumerable.Range(0, Tiles.KindCount).Count(k => counts[k] > 0 && Tiles.IsTerminalOrHonor(k)) >= 9;

        return new RcTurnOptions
        {
            CanTsumo = tsumo is not null,
            TsumoScore = tsumo,
            ConcealedKongs = concealed,
            AddKongs = add,
            RiichiDiscards = riichi,
            CanAbandon = abandon,
            MustDiscardDrawn = p.Riichi,
            Forbidden = p.Forbidden.ToList(),
        };
    }

    bool KongKeepsWaits(RcPlayer p, int kind)
    {
        var before = p.Hand.ToList();
        before.Remove(DrawnTile!.Value);
        var waitsBefore = RcHand.Waits(RcTiles.KindCounts(before), p.Melds);
        var after = p.Hand.Where(t => RcTiles.Kind(t) != kind).ToList();
        var melds = p.Melds.Append(new RcMeld(MeldType.Kong, kind, [], true)).ToList();
        var counts = RcTiles.KindCounts(after);
        // The kan changes nothing only if every reading of the ready hand keeps those four as a set.
        return waitsBefore.Count > 0 && RcHand.Waits(counts, melds).SequenceEqual(waitsBefore);
    }

    public bool Apply(int seat, RcAction a)
    {
        if (seat is < 0 or > 3) return false;
        switch (Phase)
        {
            case MjPhase.Turn when seat == CurrentSeat:
                return ApplyTurn(seat, a);
            case MjPhase.Claim or MjPhase.RobKong:
                return ApplyClaim(seat, a);
            case MjPhase.HandOver when a.Type == RcActionType.Ready:
                if (Ready[seat]) return false;
                Ready[seat] = true;
                if (Ready.All(r => r)) NextHand();
                return true;
            default:
                return false;
        }
    }

    bool ApplyTurn(int seat, RcAction a)
    {
        var p = Players[seat];
        var opts = GetTurnOptions(seat)!;
        switch (a.Type)
        {
            case RcActionType.Discard or RcActionType.Riichi:
            {
                if (!p.Hand.Contains(a.Tile)) return false;
                if (a.Type == RcActionType.Riichi && !opts.RiichiDiscards.Any(r => RcTiles.Kind(r) == RcTiles.Kind(a.Tile))) return false;
                if (p.Riichi && a.Tile != DrawnTile) return false;
                if (p.Forbidden.Contains(RcTiles.Kind(a.Tile)) && p.Hand.Any(t => !p.Forbidden.Contains(RcTiles.Kind(t)))) return false;
                bool tsumogiri = a.Tile == DrawnTile;
                bool declaring = a.Type == RcActionType.Riichi;
                if (!declaring && p.Riichi) p.Ippatsu = false;   // their go-round since riichi has passed
                p.Hand.Remove(a.Tile);
                p.Discards.Add(new RcDiscard(a.Tile, declaring, tsumogiri));
                p.TempFuriten = false;
                p.Forbidden.Clear();
                LastDiscard = a.Tile;
                LastDiscarder = seat;
                _justDrew = false;
                _rinshan = false;
                DrawnTile = null;
                _riichiPending = declaring;
                OpenClaimWindow(seat, a.Tile);
                return true;
            }
            case RcActionType.Tsumo:
            {
                if (!opts.CanTsumo || DrawnTile is not int dt) return false;
                FinishWins([(seat, opts.TsumoScore!)], dt, selfDrawn: true, discarder: -1);
                return true;
            }
            case RcActionType.ConcealedKong:
            {
                if (!opts.ConcealedKongs.Contains(a.Tile)) return false;
                var tiles = p.Hand.Where(t => RcTiles.Kind(t) == a.Tile).ToList();
                p.Hand.RemoveAll(t => RcTiles.Kind(t) == a.Tile);
                p.Melds.Add(new RcMeld(MeldType.Kong, a.Tile, tiles, true));
                AddLog(new(RcLogKind.ConcealedKong, seat, Tile: tiles[0]));
                DeclareKong(seat);
                Draw(seat, rinshan: true);
                return true;
            }
            case RcActionType.AddKong:
            {
                if (!opts.AddKongs.Contains(a.Tile)) return false;
                int id = p.Hand.First(t => RcTiles.Kind(t) == a.Tile);
                p.Hand.Remove(id);
                _justDrew = false;
                DrawnTile = null;
                _kongSeat = seat;
                _kongKind = a.Tile;
                LastDiscard = id;   // the tile others may rob
                ClearClaims();
                bool anyRob = false;
                for (int s = 0; s < 4; s++)
                {
                    if (s == seat) continue;
                    var counts = RcTiles.KindCounts(Players[s].Hand);
                    counts[a.Tile]++;
                    var score = IsFuriten(s) ? null : EvaluateWin(s, counts, id, selfDrawn: false, chankan: true);
                    if (score is not null)
                    {
                        _claimOptions[s] = new RcClaimOptions { Tile = id, FromSeat = seat, Ron = true, RonScore = score };
                        anyRob = true;
                    }
                }
                if (anyRob) { Phase = MjPhase.RobKong; NewPhase(); }
                else CompleteAddKong();
                return true;
            }
            case RcActionType.NineTerminals:
            {
                if (!opts.CanAbandon) return false;
                AbortiveDraw(RcDrawKind.NineTerminals);
                return true;
            }
            default:
                return false;
        }
    }

    /// <summary>After any kan: breaks ippatsu, shows the next indicator and moves a tile to the dead wall.</summary>
    void DeclareKong(int seat)
    {
        _kongSeats.Add(seat);
        _noCallsYet = false;
        foreach (var q in Players) q.Ippatsu = false;
        if (_live.Count > 0) _live.RemoveAt(_live.Count - 1);
    }

    void CompleteAddKong()
    {
        var p = Players[_kongSeat];
        int idx = p.Melds.FindIndex(m => m.Type == MeldType.Pung && m.Kind == _kongKind);
        var old = p.Melds[idx];
        p.Melds[idx] = old with { Type = MeldType.Kong, Tiles = [.. old.Tiles, LastDiscard] };
        AddLog(new(RcLogKind.AddKong, _kongSeat, Tile: LastDiscard));
        int seat = _kongSeat;
        _kongSeat = _kongKind = -1;
        ClearClaims();
        DeclareKong(seat);
        Draw(seat, rinshan: true);
    }

    // ------------------------------------------------------------------ claims

    void OpenClaimWindow(int discarder, int tile)
    {
        ClearClaims();
        bool any = false;
        for (int s = 0; s < 4; s++)
        {
            if (s == discarder) continue;
            var o = ComputeClaim(s, tile, discarder);
            if (o.Any) { _claimOptions[s] = o; any = true; }
        }
        if (any) { Phase = MjPhase.Claim; CurrentSeat = discarder; NewPhase(); }
        else AfterDiscard(discarder, called: false);
    }

    RcClaimOptions ComputeClaim(int seat, int tile, int discarder)
    {
        var p = Players[seat];
        int kind = RcTiles.Kind(tile);
        var counts = RcTiles.KindCounts(p.Hand);
        counts[kind]++;
        var score = IsFuriten(seat) ? null : EvaluateWin(seat, counts, tile, selfDrawn: false, chankan: false);
        counts[kind]--;
        // Nothing but a win on the very last discard, and no calls for a player in riichi.
        bool canCall = _live.Count > 0 && !p.Riichi;
        var chis = new List<int>();
        if (canCall && seat == (discarder + 1) % 4 && Tiles.IsSuited(kind))
            for (int start = kind - 2; start <= kind; start++)
            {
                if (start < kind / 9 * 9 || start % 9 > 6) continue;
                bool ok = true;
                for (int k = start; k < start + 3; k++)
                    if (k != kind && counts[k] == 0) ok = false;
                if (ok && !LeavesOnlyForbidden(p, kind, start)) chis.Add(start);
            }
        return new RcClaimOptions
        {
            Tile = tile,
            FromSeat = discarder,
            Ron = score is not null,
            RonScore = score,
            Pon = canCall && counts[kind] >= 2 && !LeavesOnlyForbidden(p, kind, -1),
            Kong = canCall && counts[kind] >= 3 && KongCount < MaxKongs,
            Chis = chis,
        };
    }

    /// <summary>Kinds that can't be discarded after calling: the called kind, and the other end of a run.</summary>
    static HashSet<int> ForbiddenAfter(int kind, int chiStart)
    {
        var f = new HashSet<int> { kind };
        if (chiStart >= 0)
        {
            int r = kind % 9;
            if (kind == chiStart && r <= 5) f.Add(kind + 3);
            if (kind == chiStart + 2 && r >= 3) f.Add(kind - 3);
        }
        return f;
    }

    /// <summary>A call is refused if every tile left afterwards would be one that can't be discarded.</summary>
    static bool LeavesOnlyForbidden(RcPlayer p, int kind, int chiStart)
    {
        var left = p.Hand.Select(RcTiles.Kind).ToList();
        if (chiStart >= 0) { for (int k = chiStart; k < chiStart + 3; k++) if (k != kind) left.Remove(k); }
        else { left.Remove(kind); left.Remove(kind); }
        var f = ForbiddenAfter(kind, chiStart);
        return left.All(f.Contains);
    }

    bool ApplyClaim(int seat, RcAction a)
    {
        var o = _claimOptions[seat];
        if (o is null || _claimResponses[seat] is not null) return false;
        bool ok = a.Type switch
        {
            RcActionType.Pass => true,
            RcActionType.Ron => o.Ron,
            RcActionType.Pon => o.Pon && Phase == MjPhase.Claim,
            RcActionType.Kong => o.Kong && Phase == MjPhase.Claim,
            RcActionType.Chi => o.Chis.Contains(a.Tile) && Phase == MjPhase.Claim,
            _ => false,
        };
        if (!ok) return false;
        _claimResponses[seat] = a;
        if (o.Ron && a.Type != RcActionType.Ron) _passedWin[seat] = true;
        if (!PendingClaimSeats().Any()) ResolveClaims();
        return true;
    }

    /// <summary>Players who could have won on this tile but didn't are furiten (until their next discard, or for the hand in riichi).</summary>
    void MarkPassedWins(int tileKind, int discarder, IReadOnlyCollection<int> winners)
    {
        for (int s = 0; s < 4; s++)
        {
            if (s == discarder || winners.Contains(s)) continue;
            if (_passedWin[s] || Waits(s).Contains(tileKind))
            {
                var p = Players[s];
                if (p.Riichi) p.RiichiFuriten = true;
                else p.TempFuriten = true;
            }
        }
    }

    void ResolveClaims()
    {
        var winners = new List<int>();
        int from = Phase == MjPhase.RobKong ? _kongSeat : LastDiscarder;
        for (int i = 1; i <= 3; i++)
        {
            int s = (from + i) % 4;
            if (_claimResponses[s] is { Type: RcActionType.Ron }) winners.Add(s);
        }
        if (winners.Count > 0)
        {
            bool chankan = Phase == MjPhase.RobKong;
            if (!chankan) Players[from].Discards[^1].Claimed = true;
            _riichiPending = false;   // a riichi tile that wins for someone else is not a riichi
            FinishWins(winners.Select(s => (s, _claimOptions[s]!.RonScore!)).ToList(), LastDiscard, selfDrawn: false, discarder: from);
            return;
        }
        MarkPassedWins(RcTiles.Kind(LastDiscard), from, []);

        if (Phase == MjPhase.RobKong) { CompleteAddKong(); return; }

        int discarder = LastDiscarder;
        int t = LastDiscard, kind = RcTiles.Kind(t);
        for (int i = 1; i <= 3; i++)
        {
            int s = (discarder + i) % 4;
            if (_claimResponses[s] is { Type: RcActionType.Kong or RcActionType.Pon } r)
            {
                EstablishRiichi(discarder);
                Players[discarder].Discards[^1].Claimed = true;
                var hand = Players[s].Hand;
                int take = r.Type == RcActionType.Kong ? 3 : 2;
                // Keep a red five in hand only if it isn't needed.
                var used = hand.Where(h => RcTiles.Kind(h) == kind).OrderByDescending(RcTiles.IsRed).Take(take).ToList();
                foreach (var u in used) hand.Remove(u);
                var type = r.Type == RcActionType.Kong ? MeldType.Kong : MeldType.Pung;
                Players[s].Melds.Add(new RcMeld(type, kind, [.. used, t], false, t, discarder));
                OnCall();
                if (type == MeldType.Kong)
                {
                    AddLog(new(RcLogKind.Kong, s, discarder, t));
                    DeclareKong(s);
                    ClearClaims();
                    Draw(s, rinshan: true);
                }
                else
                {
                    AddLog(new(RcLogKind.Pon, s, discarder, t));
                    foreach (var f in ForbiddenAfter(kind, -1)) Players[s].Forbidden.Add(f);
                    ClearClaims();
                    StartClaimedTurn(s);
                }
                return;
            }
        }
        int next = (discarder + 1) % 4;
        if (_claimResponses[next] is { Type: RcActionType.Chi } chi)
        {
            EstablishRiichi(discarder);
            Players[discarder].Discards[^1].Claimed = true;
            var hand = Players[next].Hand;
            var used = new List<int>();
            for (int k = chi.Tile; k < chi.Tile + 3; k++)
                if (k != kind)
                {
                    int id = hand.Where(h => RcTiles.Kind(h) == k).OrderByDescending(RcTiles.IsRed).First();
                    hand.Remove(id);
                    used.Add(id);
                }
            used.Add(t);
            Players[next].Melds.Add(new RcMeld(MeldType.Chow, chi.Tile, used.OrderBy(RcTiles.Kind).ToList(), false, t, discarder));
            OnCall();
            AddLog(new(RcLogKind.Chi, next, discarder, t));
            foreach (var f in ForbiddenAfter(kind, chi.Tile)) Players[next].Forbidden.Add(f);
            ClearClaims();
            StartClaimedTurn(next);
            return;
        }
        ClearClaims();
        AfterDiscard(discarder, called: false);
    }

    void OnCall()
    {
        _noCallsYet = false;
        foreach (var q in Players) q.Ippatsu = false;
    }

    /// <summary>The riichi tile wasn't won on: the riichi stands, with its 1,000 points on the table.</summary>
    void EstablishRiichi(int seat)
    {
        if (!_riichiPending) return;
        _riichiPending = false;
        var p = Players[seat];
        p.Riichi = true;
        p.Ippatsu = true;
        p.DoubleRiichi = _noCallsYet && p.Discards.Count == 1;
        p.Score -= 1000;
        RiichiSticks++;
        AddLog(new(RcLogKind.Riichi, seat));
    }

    void AfterDiscard(int discarder, bool called)
    {
        if (!called) MarkPassedWins(RcTiles.Kind(LastDiscard), discarder, []);
        EstablishRiichi(discarder);
        if (_noCallsYet && Players.All(q => q.Discards.Count == 1))
        {
            int k = RcTiles.Kind(Players[0].Discards[0].Tile);
            if (Tiles.IsWind(k) && Players.All(q => RcTiles.Kind(q.Discards[0].Tile) == k)) { AbortiveDraw(RcDrawKind.FourWinds); return; }
        }
        if (Players.All(q => q.Riichi)) { AbortiveDraw(RcDrawKind.FourRiichi); return; }
        if (KongCount == MaxKongs && _kongSeats.Distinct().Count() > 1) { AbortiveDraw(RcDrawKind.FourKongs); return; }
        if (_live.Count == 0) { ExhaustiveDraw(); return; }
        Draw((discarder + 1) % 4, rinshan: false);
    }

    void StartClaimedTurn(int seat)
    {
        CurrentSeat = seat;
        Phase = MjPhase.Turn;
        DrawnTile = null;
        _justDrew = false;
        _rinshan = false;
        NewPhase();
    }

    // ------------------------------------------------------------------ results

    void FinishWins(List<(int Seat, RcScore Score)> winners, int tile, bool selfDrawn, int discarder)
    {
        var delta = new int[4];
        var wins = new List<RcWin>();
        for (int i = 0; i < winners.Count; i++)
        {
            var (seat, score) = winners[i];
            bool dealer = seat == Dealer;
            // Honba and the riichi sticks go to the first winner only.
            int honba = i == 0 ? Honba : 0;
            int got = 0;
            if (selfDrawn)
            {
                var (fromDealer, fromOthers) = RcScoring.TsumoPoints(score.Basic, dealer);
                for (int s = 0; s < 4; s++)
                {
                    if (s == seat) continue;
                    int pay = (s == Dealer ? fromDealer : fromOthers) + 100 * honba;
                    delta[s] -= pay;
                    got += pay;
                }
            }
            else
            {
                got = RcScoring.RonPoints(score.Basic, dealer) + 300 * honba;
                delta[discarder] -= got;
            }
            if (i == 0) got += 1000 * RiichiSticks;
            delta[seat] += got;
            wins.Add(new RcWin(seat, tile, selfDrawn, discarder, score, got));
            AddLog(new(selfDrawn ? RcLogKind.Tsumo : RcLogKind.Ron, seat, discarder, tile, got));
        }
        int sticks = RiichiSticks;
        RiichiSticks = 0;
        for (int s = 0; s < 4; s++) Players[s].Score += delta[s];
        bool riichiWin = winners.Any(w => Players[w.Seat].Riichi);
        LastResult = new RcHandResult
        {
            Wins = wins,
            Delta = delta,
            Dealer = Dealer,
            Honba = Honba,
            RiichiSticks = sticks,
            DoraIndicators = DoraIndicators,
            UraIndicators = riichiWin ? UraIndicators : [],
            Hands = HandsWith(winners.Select(w => w.Seat), selfDrawn ? -1 : tile),
        };
        EnterHandOver();
    }

    List<int>[] HandsWith(IEnumerable<int> winners, int ronTile)
    {
        var set = winners.ToHashSet();
        return Players.Select((p, s) =>
        {
            var h = p.Hand.ToList();
            if (set.Contains(s) && ronTile >= 0) h.Add(ronTile);
            return h;
        }).ToArray();
    }

    void ExhaustiveDraw()
    {
        var tenpai = Enumerable.Range(0, 4).Select(s => Waits(s).Count > 0).ToArray();
        int ready = tenpai.Count(t => t);
        var delta = new int[4];
        if (ready is > 0 and < 4)
            for (int s = 0; s < 4; s++) delta[s] = tenpai[s] ? 3000 / ready : -3000 / (4 - ready);
        for (int s = 0; s < 4; s++) Players[s].Score += delta[s];
        LastResult = new RcHandResult
        {
            Draw = RcDrawKind.Exhaustive,
            Tenpai = tenpai,
            Delta = delta,
            Dealer = Dealer,
            Honba = Honba,
            RiichiSticks = RiichiSticks,
            DoraIndicators = DoraIndicators,
            Hands = HandsWith([], -1),
        };
        AddLog(new(RcLogKind.Exhaustive));
        EnterHandOver();
    }

    void AbortiveDraw(RcDrawKind kind)
    {
        LastResult = new RcHandResult
        {
            Draw = kind,
            Dealer = Dealer,
            Honba = Honba,
            RiichiSticks = RiichiSticks,
            DoraIndicators = DoraIndicators,
            Hands = HandsWith([], -1),
        };
        AddLog(new(RcLogKind.Abortive, CurrentSeat, Value: (int)kind));
        EnterHandOver();
    }

    void EnterHandOver()
    {
        ClearClaims();
        DrawnTile = null;
        _justDrew = false;
        _riichiPending = false;
        Array.Clear(Ready);
        Phase = MjPhase.HandOver;
        NewPhase();
    }

    void NextHand()
    {
        var r = LastResult!;
        bool dealerKeeps = r.IsDraw
            ? r.Draw != RcDrawKind.Exhaustive || r.Tenpai[Dealer]
            : r.Wins.Any(w => w.Winner == Dealer);
        Honba = r.IsDraw || dealerKeeps ? Honba + 1 : 0;
        if (!dealerKeeps)
        {
            Dealer = (Dealer + 1) % 4;
            if (Dealer == 0) RoundWind++;
        }
        bool bust = Players.Any(p => p.Score < 0);
        // Safety cap so endless dealer repeats still finish the match.
        if (bust || RoundWind >= Settings.Rounds || HandNumber >= Settings.Rounds * 16)
        {
            // Riichi sticks still on the table go to the leader.
            int top = Enumerable.Range(0, 4).MaxBy(s => Players[s].Score);
            Players[top].Score += 1000 * RiichiSticks;
            RiichiSticks = 0;
            Phase = MjPhase.MatchOver;
            AddLog(new(RcLogKind.MatchOver));
            NewPhase();
            return;
        }
        StartHand();
    }

    /// <summary>What happens for a player who runs out of time (or is away).</summary>
    public RcAction AutoAction(int seat)
    {
        switch (Phase)
        {
            case MjPhase.Turn when seat == CurrentSeat:
            {
                var opts = GetTurnOptions(seat)!;
                if (opts.CanTsumo) return new RcAction(RcActionType.Tsumo);
                var p = Players[seat];
                if (DrawnTile is int d) return new RcAction(RcActionType.Discard, d);
                int tile = p.Hand.LastOrDefault(t => !p.Forbidden.Contains(RcTiles.Kind(t)), p.Hand[^1]);
                return new RcAction(RcActionType.Discard, tile);
            }
            case MjPhase.Claim or MjPhase.RobKong:
                return GetClaimOptions(seat) is { Ron: true } ? new RcAction(RcActionType.Ron) : new RcAction(RcActionType.Pass);
            default:
                return new RcAction(RcActionType.Ready);
        }
    }

    void ClearClaims()
    {
        Array.Clear(_claimOptions);
        Array.Clear(_claimResponses);
        Array.Clear(_passedWin);
    }

    void AddLog(RcLogEntry entry)
    {
        _log.Add(entry);
        if (_log.Count > 40) _log.RemoveAt(0);
    }

    void NewPhase() => PhaseVersion++;
}
