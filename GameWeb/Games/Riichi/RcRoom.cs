using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Mahjong;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Riichi;

public sealed class RcRoomSettings
{
    /// <summary>1 = East round only, 2 = East and South.</summary>
    public int Rounds { get; set; } = 1;
    /// <summary>Seconds a player has to discard; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill empty seats with computer players and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    public RcLevel BotLevel { get; set; } = RcLevel.Medium;

    public int ClaimSeconds => TurnSeconds == 0 ? 20 : 10;
}

public sealed record RcSeatView(
    int Seat, string Name, bool IsBot, int BotIndex, bool Connected, bool Away, int Wind, bool IsDealer, int Score,
    int HandCount, IReadOnlyList<int>? Hand, IReadOnlyList<RcMeld> Melds, IReadOnlyList<RcDiscardView> Discards,
    bool Riichi, bool Ready);

public sealed record RcDiscardView(int Tile, bool Riichi, bool Claimed, bool Tsumogiri);

public sealed class RcView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required RcRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public MjPhase Phase { get; init; }
    public int CurrentSeat { get; init; }
    public int Dealer { get; init; }
    public int RoundWind { get; init; }
    /// <summary>The dealer's number in the round: East 1 … East 4.</summary>
    public int DealerNumber { get; init; }
    public int Honba { get; init; }
    public int RiichiSticks { get; init; }
    public int WallCount { get; init; }
    public IReadOnlyList<int> DoraIndicators { get; init; } = [];
    public IReadOnlyList<RcSeatView> Seats { get; init; } = [];
    public int LastDiscard { get; init; } = -1;
    public int LastDiscarder { get; init; } = -1;
    public int? DrawnTile { get; init; }
    public RcTurnOptions? Turn { get; init; }
    public RcClaimOptions? Claim { get; init; }
    public bool Responded { get; init; }
    /// <summary>My waits while my 13-tile hand is ready (shown to help), and whether I'm furiten.</summary>
    public IReadOnlyList<int> MyWaits { get; init; } = [];
    public bool MyFuriten { get; init; }
    public RcHandResult? Result { get; init; }
    public IReadOnlyList<RcLogEntry> Log { get; init; } = [];
    public int PhaseVersion { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }
}

public sealed class RcRoom : Room
{
    static readonly TimeSpan BotTurnDelay = TimeSpan.FromMilliseconds(900);
    static readonly TimeSpan BotClaimDelay = TimeSpan.FromMilliseconds(700);
    /// <summary>A player in riichi who can only discard the tile drawn gets it discarded for them after this.</summary>
    static readonly TimeSpan RiichiAutoDiscard = TimeSpan.FromMilliseconds(900);
    static readonly TimeSpan HandOverAutoReady = TimeSpan.FromSeconds(45);

    RcGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _matchStartedAt;
    bool _matchArchived;

    public RcRoom(string code, RcRoomSettings settings) : base(code, 4)
    {
        Settings = settings;
    }

    public override string GameKey => "riichi-mahjong";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public RcRoomSettings Settings { get; }

    protected override void OnPlayerSeated(int seat)
    {
        if (Settings.QuickPlay && !Started) StartLocked();
    }

    public override bool Start(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (Started || playerId != HostId) return false;
            StartLocked();
        }
        NotifyChanged();
        return true;
    }

    void StartLocked()
    {
        FillEmptySeatsWithBots();
        NewMatch();
        Started = true;
    }

    void NewMatch()
    {
        _game = new RcGame(new RcSettings { Rounds = Settings.Rounds });
        _game.StartMatch();
        _matchStartedAt = DateTime.UtcNow;
        CountMatch();
        _matchArchived = false;
        _lastPhaseVersion = -1;
    }

    /// <summary>Queues the match for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: MjPhase.MatchOver } g || _matchArchived) return;
        _matchArchived = true;
        var players = Enumerable.Range(0, 4).Select(seat => new FinishedPlayer(
            seat, null, Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, g.Players[seat].Score)).ToList();
        string details = JsonSerializer.Serialize(new { rounds = Settings.Rounds, botLevel = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(
            GameType.RiichiMahjong, Code, _matchStartedAt, DateTime.UtcNow,
            Result: 1, Reason: 0, g.HandNumber, Moves: null, details, players, BookMoves: []));
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: MjPhase.MatchOver }; }
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: MjPhase.MatchOver } || playerId != HostId) return false;
            NewMatch();
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, RcAction action)
    {
        bool ok;
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is null || seat < 0) return false;
            ok = _game.Apply(seat, action);
            if (ok) ArchiveIfOver();
        }
        if (ok) NotifyChanged();
        return ok;
    }

    /// <summary>The discard the computer (Difficult) suggests, as a tile id.</summary>
    public int? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is not { Phase: MjPhase.Turn } || _game.CurrentSeat != seat) return null;
            return RcBot.SuggestDiscard(_game, seat);
        }
    }

    protected override void Paused(TimeSpan pause) => _phaseStart += pause;

    protected override bool Tick(DateTime now)
    {
        var g = _game;
        if (g is null) return false;
        SyncPhaseClock(g, now);
        var elapsed = now - _phaseStart;
        bool changed = false;

        switch (g.Phase)
        {
            case MjPhase.Turn:
            {
                int s = g.CurrentSeat;
                if (IsBotControlled(s, now))
                {
                    if (elapsed >= BotTurnDelay) changed = g.Apply(s, RcBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : RcLevel.Medium));
                }
                else if (g.GetTurnOptions(s) is { MustDiscardDrawn: true, CanTsumo: false, ConcealedKongs.Count: 0 } && g.DrawnTile is int drawn)
                {
                    if (elapsed >= RiichiAutoDiscard) changed = g.Apply(s, new RcAction(RcActionType.Discard, drawn));
                }
                else if (Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds)
                    changed = g.Apply(s, g.AutoAction(s));
                break;
            }
            case MjPhase.Claim or MjPhase.RobKong:
            {
                var pending = g.PendingClaimSeats().ToList();
                bool timedOut = elapsed.TotalSeconds >= Settings.ClaimSeconds;
                if (elapsed < BotClaimDelay) break;
                foreach (var s in pending)
                {
                    if (g.Phase is not (MjPhase.Claim or MjPhase.RobKong)) break;
                    if (IsBotControlled(s, now)) changed |= g.Apply(s, RcBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : RcLevel.Medium));
                    else if (timedOut) changed |= g.Apply(s, g.AutoAction(s));
                }
                break;
            }
            case MjPhase.HandOver:
            {
                for (int s = 0; s < 4 && g.Phase == MjPhase.HandOver; s++)
                {
                    if (g.Ready[s]) continue;
                    bool auto = IsBotControlled(s, now) || IsAway(s) || elapsed >= HandOverAutoReady;
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new RcAction(RcActionType.Ready));
                }
                break;
            }
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    void SyncPhaseClock(RcGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public RcView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new RcView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobbySeats };

            bool reveal = g.Phase is MjPhase.HandOver or MjPhase.MatchOver;
            var seats = new RcSeatView[4];
            for (int s = 0; s < 4; s++)
            {
                var p = g.Players[s];
                IReadOnlyList<int>? hand = s == me ? p.Hand.ToList()
                    : reveal && g.LastResult is { } r ? r.Hands[s] : null;
                seats[s] = new RcSeatView(s, Seats[s].Name, Seats[s].IsBot, Seats[s].BotIndex, Seats[s].Connected, IsAway(s),
                    g.SeatWind(s), g.Dealer == s, p.Score, p.Hand.Count, hand, p.Melds.ToList(),
                    p.Discards.Select(d => new RcDiscardView(d.Tile, d.Riichi, d.Claimed, d.Tsumogiri)).ToList(),
                    p.Riichi, g.Ready[s]);
            }

            var now = Clock();
            SyncPhaseClock(g, now);
            double? left = null;
            double total = 0;
            var elapsed = (now - _phaseStart).TotalSeconds;
            if (me >= 0)
            {
                if (g.Phase == MjPhase.Turn && g.CurrentSeat == me && Settings.TurnSeconds > 0) total = Settings.TurnSeconds;
                else if (g.GetClaimOptions(me) is not null) total = Settings.ClaimSeconds;
                else if (g.Phase == MjPhase.HandOver && !g.Ready[me]) total = HandOverAutoReady.TotalSeconds;
                if (total > 0) left = Math.Max(0, total - elapsed);
            }

            // Waits are shown while my hand holds 13 tiles (between turns, or once I've discarded).
            IReadOnlyList<int> waits = [];
            bool furiten = false;
            if (me >= 0 && g.Phase is MjPhase.Turn or MjPhase.Claim or MjPhase.RobKong && g.Players[me].Hand.Count % 3 == 1)
            {
                waits = g.Waits(me);
                furiten = waits.Count > 0 && g.IsFuriten(me);
            }

            return new RcView
            {
                Code = Code,
                MySeat = me,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobbySeats,
                Phase = g.Phase,
                CurrentSeat = g.CurrentSeat,
                Dealer = g.Dealer,
                RoundWind = g.RoundWind,
                DealerNumber = g.Dealer + 1,
                Honba = g.Honba,
                RiichiSticks = g.RiichiSticks,
                WallCount = g.WallCount,
                DoraIndicators = g.DoraIndicators,
                Seats = seats,
                LastDiscard = g.LastDiscard,
                LastDiscarder = g.LastDiscarder,
                DrawnTile = me >= 0 && g.CurrentSeat == me ? g.DrawnTile : null,
                Turn = me >= 0 ? g.GetTurnOptions(me) : null,
                Claim = me >= 0 ? g.GetClaimOptions(me) : null,
                Responded = me >= 0 && g.HasResponded(me),
                MyWaits = waits,
                MyFuriten = furiten,
                Result = g.LastResult,
                Log = g.Log.TakeLast(8).ToList(),
                PhaseVersion = g.PhaseVersion,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
