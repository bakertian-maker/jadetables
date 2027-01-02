using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.TienLen;

public sealed class TlRoomSettings
{
    /// <summary>How many deals make a match.</summary>
    public int Deals { get; set; } = 8;
    /// <summary>Seconds a player has to play; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill empty seats with computer players and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    public TlLevel BotLevel { get; set; } = TlLevel.Medium;
}

/// <summary>
/// One seat as a viewer sees it. <paramref name="Hand"/> is filled in only for the viewer (and for everyone once a deal is over).
/// <paramref name="Passed"/>: sitting out this trick. <paramref name="OutPlace"/>: 1–3 once out of the deal, else 0.
/// </summary>
public sealed record TlSeatView(
    int Seat, string Name, bool IsBot, int BotIndex, bool Connected, bool Away,
    int CardCount, IReadOnlyList<int>? Hand, TlTrickAction? Trick, int Score, bool Ready,
    bool Passed, int OutPlace, bool Frozen);

public sealed class TlView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required TlRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public TlPhase Phase { get; init; }
    public int DealNumber { get; init; }
    public int CurrentSeat { get; init; } = -1;
    public IReadOnlyList<TlSeatView> Seats { get; init; } = [];
    public TlCombo? LastCombo { get; init; }
    public int LastSeat { get; init; } = -1;
    public bool MustPlayThreeOfSpades { get; init; }
    public TlDealResult? Result { get; init; }
    public IReadOnlyList<int> Winners { get; init; } = [];
    public IReadOnlyList<TlLogEntry> Log { get; init; } = [];
    public int PhaseVersion { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }

    public TlSeatView? Me => MySeat >= 0 ? Seats[MySeat] : null;
    public bool MyTurn => MySeat >= 0 && Phase == TlPhase.Playing && CurrentSeat == MySeat;
    public bool Leading => MyTurn && LastCombo is null;
}

/// <summary>A four-seat Tiến lên room; everyone plays for themselves.</summary>
public sealed class TlRoom : Room
{
    static readonly TimeSpan BotTurnDelay = TimeSpan.FromMilliseconds(1000);
    static readonly TimeSpan DealOverAutoReady = TimeSpan.FromSeconds(45);

    TlGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _matchStartedAt;
    bool _matchArchived;

    public TlRoom(string code, TlRoomSettings settings) : base(code, TlGame.Players)
    {
        Settings = settings;
    }

    public override string GameKey => "tien-len";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public TlRoomSettings Settings { get; }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: TlPhase.MatchOver }; }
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
        _game = new TlGame(new TlSettings { Deals = Settings.Deals });
        _game.StartMatch();
        _matchStartedAt = DateTime.UtcNow;
        CountMatch();
        _matchArchived = false;
        _lastPhaseVersion = -1;
    }

    /// <summary>Queues the match for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: TlPhase.MatchOver } g || _matchArchived) return;
        _matchArchived = true;
        // Saved like Mahjong: each player's final score; the place comes from the scores.
        var players = Enumerable.Range(0, TlGame.Players).Select(seat => new FinishedPlayer(
            seat, null, Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, g.Scores[seat])).ToList();
        string details = JsonSerializer.Serialize(new { deals = Settings.Deals, level = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(
            GameType.TienLen, Code, _matchStartedAt, DateTime.UtcNow,
            Result: 0, Reason: 0, g.DealNumber, Moves: null, details, players, BookMoves: []));
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: TlPhase.MatchOver } || Array.FindIndex(Seats, s => s.PlayerId == playerId) < 0) return false;
            NewMatch();
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, TlAction action)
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
    public TlAction? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is not { Phase: TlPhase.Playing } g || seat < 0 || g.CurrentSeat != seat) return null;
            return TlBot.Decide(g, seat, TlLevel.Difficult, new Random(1));   // the same answer when asked again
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
            case TlPhase.Playing:
            {
                int s = g.CurrentSeat;
                if (IsBotControlled(s, now))
                {
                    if (elapsed >= BotTurnDelay) changed = g.Apply(s, TlBot.Decide(g, s, Settings.BotLevel));
                }
                else if (Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds)
                    changed = g.Apply(s, g.AutoAction(s));
                break;
            }
            case TlPhase.DealOver:
                for (int s = 0; s < TlGame.Players && g.Phase == TlPhase.DealOver; s++)
                {
                    if (g.Ready[s]) continue;
                    bool auto = IsBotControlled(s, now) || IsAway(s) || elapsed >= DealOverAutoReady;
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new TlAction(TlActionType.Ready));
                }
                break;
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    void SyncPhaseClock(TlGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public TlView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new TlView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobbySeats };

            bool reveal = g.Phase is TlPhase.DealOver or TlPhase.MatchOver;
            var seats = new TlSeatView[TlGame.Players];
            for (int s = 0; s < TlGame.Players; s++)
            {
                IReadOnlyList<int>? hand = s == me ? g.Hands[s].ToList()
                    : reveal && g.LastResult is { } r ? r.Hands[s] : null;
                seats[s] = new TlSeatView(s, Seats[s].Name, Seats[s].IsBot, Seats[s].BotIndex, Seats[s].Connected, IsAway(s),
                    g.Hands[s].Count, hand, g.Phase == TlPhase.Playing ? g.Trick[s] : null, g.Scores[s], g.Ready[s],
                    g.Phase == TlPhase.Playing && g.HasPassed(s), g.Phase == TlPhase.Playing ? g.Out.ToList().IndexOf(s) + 1 : 0,
                    g.Phase == TlPhase.Playing && g.IsFrozen(s));
            }

            var now = Clock();
            SyncPhaseClock(g, now);
            double total = 0;
            if (me >= 0)
            {
                if (g.Phase == TlPhase.Playing && g.CurrentSeat == me) total = Settings.TurnSeconds;
                else if (g.Phase == TlPhase.DealOver && !g.Ready[me]) total = DealOverAutoReady.TotalSeconds;
            }
            double? left = total > 0 ? Math.Max(0, total - (now - _phaseStart).TotalSeconds) : null;

            return new TlView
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
                LastCombo = g.Phase == TlPhase.Playing ? g.LastCombo : null,
                LastSeat = g.LastSeat,
                MustPlayThreeOfSpades = g.Phase == TlPhase.Playing && g.MustPlayThreeOfSpades,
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
