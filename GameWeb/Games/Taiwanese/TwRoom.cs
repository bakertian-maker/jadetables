using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Mahjong;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Taiwanese;

public sealed class TwRoomSettings
{
    public int Rounds { get; set; } = 1;
    /// <summary>Seconds a player has to discard; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill empty seats with bots and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>How well the computer players play.</summary>
    public MjLevel BotLevel { get; set; } = MjLevel.Medium;

    public int ClaimSeconds => TurnSeconds == 0 ? 20 : 10;
}

public sealed record TwSeatView(
    int Seat, string Name, bool IsBot, bool Connected, bool Away, int Wind, bool IsDealer, int Score,
    int HandCount, IReadOnlyList<int>? Hand, IReadOnlyList<Meld> Melds, IReadOnlyList<DiscardTile> Discards,
    IReadOnlyList<int> Flowers, bool Ready, int BotIndex);

public sealed class TwView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required TwRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public MjPhase Phase { get; init; }
    public int CurrentSeat { get; init; }
    public int Dealer { get; init; }
    public int PrevailingWind { get; init; }
    public int HandNumber { get; init; }
    public int WallCount { get; init; }
    public int Streak { get; init; }
    public IReadOnlyList<TwSeatView> Seats { get; init; } = [];
    public int LastDiscard { get; init; } = -1;
    public int LastDiscarder { get; init; } = -1;
    public int? DrawnTile { get; init; }
    public TwTurnOptions? Turn { get; init; }
    public TwClaimOptions? Claim { get; init; }
    /// <summary>What my ready hand waits for, and while I choose a discard, what each one would leave me waiting for.</summary>
    public IReadOnlyList<MjWait> Waits { get; init; } = [];
    public IReadOnlyDictionary<int, IReadOnlyList<MjWait>>? WaitsAfter { get; init; }
    public bool Responded { get; init; }
    public TwHandResult? Result { get; init; }
    public IReadOnlyList<TwLogEntry> Log { get; init; } = [];
    public int PhaseVersion { get; init; }
    /// <summary>Seconds left for the player who must act now (null if no limit).</summary>
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }
}

public sealed class TwRoom : Room
{
    static readonly TimeSpan BotTurnDelay = TimeSpan.FromMilliseconds(900);
    static readonly TimeSpan BotClaimDelay = TimeSpan.FromMilliseconds(700);
    static readonly TimeSpan HandOverAutoReady = TimeSpan.FromSeconds(45);

    TwGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;

    public TwRoom(string code, TwRoomSettings settings) : base(code, 4)
    {
        Settings = settings;
    }

    public override string GameKey => "taiwanese-mahjong";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public TwRoomSettings Settings { get; }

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

    DateTime _matchStartedAt;
    bool _matchArchived;

    void NewMatch()
    {
        _game = new TwGame(new TwSettings { Rounds = Settings.Rounds });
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
            GameType.TaiwaneseMahjong, Code, _matchStartedAt, DateTime.UtcNow,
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

    public bool Act(string playerId, MjAction action)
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

    public int? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is not { Phase: MjPhase.Turn } || _game.CurrentSeat != seat) return null;
            return TwBot.SuggestDiscard(_game, seat);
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
                    if (elapsed >= BotTurnDelay) changed = g.Apply(s, TwBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : MjLevel.Difficult));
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
                    if (IsBotControlled(s, now)) changed |= g.Apply(s, TwBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : MjLevel.Difficult));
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
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new MjAction(MjActionType.Ready));
                }
                break;
            }
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    /// <summary>Starts the clock for a new phase the first time anyone sees it (a tick or a view).</summary>
    void SyncPhaseClock(TwGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public TwView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new TwView { Code = Code, MySeat = me, IsHost = playerId == HostId, Started = false, Settings = Settings, LobbySeats = lobbySeats };

            bool reveal = g.Phase is MjPhase.HandOver or MjPhase.MatchOver;
            var seats = new TwSeatView[4];
            for (int s = 0; s < 4; s++)
            {
                var p = g.Players[s];
                IReadOnlyList<int>? hand = s == me ? p.Hand.ToList()
                    : reveal && g.LastResult is { } r ? r.Hands[s] : null;
                seats[s] = new TwSeatView(s, Seats[s].Name, Seats[s].IsBot, Seats[s].Connected, IsAway(s),
                    g.SeatWind(s), g.Dealer == s, p.Score, p.Hand.Count, hand, p.Melds.ToList(),
                    p.Discards.Select(d => new DiscardTile(d.Tile) { Claimed = d.Claimed }).ToList(),
                    p.Flowers.ToList(), g.Ready[s], Seats[s].BotIndex);
            }

            SyncPhaseClock(g, DateTime.UtcNow);
            double? left = null;
            double total = 0;
            var elapsed = (DateTime.UtcNow - _phaseStart).TotalSeconds;
            if (me >= 0)
            {
                if (g.Phase == MjPhase.Turn && g.CurrentSeat == me && Settings.TurnSeconds > 0)
                {
                    total = Settings.TurnSeconds;
                    left = Math.Max(0, total - elapsed);
                }
                else if (g.GetClaimOptions(me) is not null)
                {
                    total = Settings.ClaimSeconds;
                    left = Math.Max(0, total - elapsed);
                }
                else if (g.Phase == MjPhase.HandOver && !g.Ready[me])
                {
                    total = HandOverAutoReady.TotalSeconds;
                    left = Math.Max(0, total - elapsed);
                }
            }

            var waits = me >= 0 && g.Phase is MjPhase.Turn or MjPhase.Claim or MjPhase.RobKong ? g.WaitsOf(me) : null;

            return new TwView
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
                PrevailingWind = g.PrevailingWind,
                HandNumber = g.HandNumber,
                WallCount = g.WallCount,
                Streak = g.Streak,
                Seats = seats,
                LastDiscard = g.LastDiscard,
                LastDiscarder = g.LastDiscarder,
                DrawnTile = me >= 0 && g.CurrentSeat == me ? g.DrawnTile : null,
                Turn = me >= 0 ? g.GetTurnOptions(me) : null,
                Claim = me >= 0 ? g.GetClaimOptions(me) : null,
                Waits = waits?.Now() ?? [],
                WaitsAfter = waits?.AfterDiscard(),
                Responded = me >= 0 && g.HasResponded(me),
                Result = g.LastResult,
                Log = g.Log.TakeLast(8).ToList(),
                PhaseVersion = g.PhaseVersion,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
