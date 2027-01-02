using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.BigTwo;

public sealed class BtRoomSettings
{
    /// <summary>How many deals make a match.</summary>
    public int Deals { get; set; } = 8;
    /// <summary>A-2-3-4-5 and 2-3-4-5-6 are straights too, the two lowest.</summary>
    public bool LowStraights { get; set; }
    /// <summary>Seconds a player has to play; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill empty seats with computer players and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    public BtLevel BotLevel { get; set; } = BtLevel.Medium;
}

/// <summary>One seat as a viewer sees it. <paramref name="Hand"/> is filled in only for the viewer (and for everyone once a deal is over).</summary>
public sealed record BtSeatView(
    int Seat, string Name, bool IsBot, int BotIndex, bool Connected, bool Away,
    int CardCount, IReadOnlyList<int>? Hand, BtTrickAction? Trick, int Score, bool Ready);

public sealed class BtView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required BtRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public BtPhase Phase { get; init; }
    public int DealNumber { get; init; }
    public int CurrentSeat { get; init; } = -1;
    public IReadOnlyList<BtSeatView> Seats { get; init; } = [];
    public BtCombo? LastCombo { get; init; }
    public int LastSeat { get; init; } = -1;
    public bool MustPlayThreeOfDiamonds { get; init; }
    /// <summary>The one-card rule applies to my play: the next player has a single card left.</summary>
    public bool HighestSingleOnly { get; init; }
    public BtDealResult? Result { get; init; }
    public IReadOnlyList<int> Winners { get; init; } = [];
    public IReadOnlyList<BtLogEntry> Log { get; init; } = [];
    public int PhaseVersion { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }

    public BtSeatView? Me => MySeat >= 0 ? Seats[MySeat] : null;
    public bool MyTurn => MySeat >= 0 && Phase == BtPhase.Playing && CurrentSeat == MySeat;
    public bool Leading => MyTurn && LastCombo is null;
}

/// <summary>A four-seat Big Two room; everyone plays for themselves.</summary>
public sealed class BtRoom : Room
{
    static readonly TimeSpan BotTurnDelay = TimeSpan.FromMilliseconds(1000);
    static readonly TimeSpan DealOverAutoReady = TimeSpan.FromSeconds(45);

    BtGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _matchStartedAt;
    bool _matchArchived;

    public BtRoom(string code, BtRoomSettings settings) : base(code, BtGame.Players)
    {
        Settings = settings;
    }

    public override string GameKey => "big-two";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public BtRoomSettings Settings { get; }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: BtPhase.MatchOver }; }
    }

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
        _game = new BtGame(new BtSettings { Deals = Settings.Deals, LowStraights = Settings.LowStraights });
        _game.StartMatch();
        _matchStartedAt = DateTime.UtcNow;
        CountMatch();
        _matchArchived = false;
        _lastPhaseVersion = -1;
    }

    /// <summary>Queues the match for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: BtPhase.MatchOver } g || _matchArchived) return;
        _matchArchived = true;
        // Saved like Mahjong: each player's final score; the place comes from the scores.
        var players = Enumerable.Range(0, BtGame.Players).Select(seat => new FinishedPlayer(
            seat, null, Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, g.Scores[seat])).ToList();
        string details = JsonSerializer.Serialize(new { deals = Settings.Deals, level = Settings.BotLevel.ToString(), lowStraights = Settings.LowStraights });
        Archive.Save(new FinishedGame(
            GameType.BigTwo, Code, _matchStartedAt, DateTime.UtcNow,
            Result: 0, Reason: 0, g.DealNumber, Moves: null, details, players, BookMoves: []));
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: BtPhase.MatchOver } || Array.FindIndex(Seats, s => s.PlayerId == playerId) < 0) return false;
            NewMatch();
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, BtAction action)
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

    /// <summary>What the best computer player would do in this player's place: a play, or a pass. Null when it isn't their turn.</summary>
    public BtAction? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is not { Phase: BtPhase.Playing } g || seat < 0 || g.CurrentSeat != seat) return null;
            return BtBot.Decide(g, seat, BtLevel.Difficult, new Random(1));   // the same answer when asked again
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
            case BtPhase.Playing:
            {
                int s = g.CurrentSeat;
                if (IsBotControlled(s, now))
                {
                    if (elapsed >= BotTurnDelay) changed = g.Apply(s, BtBot.Decide(g, s, Settings.BotLevel));
                }
                else if (Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds)
                    changed = g.Apply(s, g.AutoAction(s));
                break;
            }
            case BtPhase.DealOver:
                for (int s = 0; s < BtGame.Players && g.Phase == BtPhase.DealOver; s++)
                {
                    if (g.Ready[s]) continue;
                    bool auto = IsBotControlled(s, now) || IsAway(s) || elapsed >= DealOverAutoReady;
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new BtAction(BtActionType.Ready));
                }
                break;
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    void SyncPhaseClock(BtGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public BtView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new BtView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobbySeats };

            bool reveal = g.Phase is BtPhase.DealOver or BtPhase.MatchOver;
            var seats = new BtSeatView[BtGame.Players];
            for (int s = 0; s < BtGame.Players; s++)
            {
                IReadOnlyList<int>? hand = s == me ? g.Hands[s].ToList()
                    : reveal && g.LastResult is { } r ? r.Hands[s] : null;
                seats[s] = new BtSeatView(s, Seats[s].Name, Seats[s].IsBot, Seats[s].BotIndex, Seats[s].Connected, IsAway(s),
                    g.Hands[s].Count, hand, g.Phase == BtPhase.Playing ? g.Trick[s] : null, g.Scores[s], g.Ready[s]);
            }

            var now = Clock();
            SyncPhaseClock(g, now);
            double total = 0;
            if (me >= 0)
            {
                if (g.Phase == BtPhase.Playing && g.CurrentSeat == me) total = Settings.TurnSeconds;
                else if (g.Phase == BtPhase.DealOver && !g.Ready[me]) total = DealOverAutoReady.TotalSeconds;
            }
            double? left = total > 0 ? Math.Max(0, total - (now - _phaseStart).TotalSeconds) : null;

            return new BtView
            {
                Code = Code,
                MySeat = me,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobbySeats,
                Phase = g.Phase,
                DealNumber = g.DealNumber,
                CurrentSeat = g.CurrentSeat,
                Seats = seats,
                LastCombo = g.Phase == BtPhase.Playing ? g.LastCombo : null,
                LastSeat = g.LastSeat,
                MustPlayThreeOfDiamonds = g.Phase == BtPhase.Playing && g.MustPlayThreeOfDiamonds,
                HighestSingleOnly = me >= 0 && g.Phase == BtPhase.Playing && g.NextHasOneCard(me),
                Result = g.LastResult,
                Winners = g.Winners,
                Log = g.Log.TakeLast(10).ToList(),
                PhaseVersion = g.PhaseVersion,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
