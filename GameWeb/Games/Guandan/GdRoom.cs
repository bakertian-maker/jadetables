using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Guandan;

public sealed class GdRoomSettings
{
    /// <summary>The level to win at: 14 (A) for a full game, 8 or 5 for shorter ones.</summary>
    public int TargetLevel { get; set; } = 14;
    /// <summary>Seconds a player has to play or give back a tribute card; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill empty seats with computer players and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    public GdLevel BotLevel { get; set; } = GdLevel.Medium;
}

/// <summary>One seat as a viewer sees it. <paramref name="Hand"/> is filled in only for the viewer (and for everyone once a round is over).</summary>
public sealed record GdSeatView(
    int Seat, string Name, bool IsBot, int BotIndex, bool Connected, bool Away,
    int CardCount, IReadOnlyList<int>? Hand, GdTrickAction? Trick, int Place, bool Ready);

public sealed class GdView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required GdRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public GdPhase Phase { get; init; }
    public int RoundNumber { get; init; }
    public int[] Levels { get; init; } = [2, 2];
    public int DeclarerTeam { get; init; }
    public int Level { get; init; } = 2;
    public int CurrentSeat { get; init; } = -1;
    public IReadOnlyList<GdSeatView> Seats { get; init; } = [];
    public GdCombo? LastCombo { get; init; }
    public int LastSeat { get; init; } = -1;
    public IReadOnlyList<GdTribute> Tributes { get; init; } = [];
    public bool AntiTribute { get; init; }
    /// <summary>The tribute I must give a card back for, and the cards I may give.</summary>
    public GdTribute? MyReturn { get; init; }
    public IReadOnlyList<int> ReturnChoices { get; init; } = [];
    public GdRoundResult? Result { get; init; }
    public int? Winner { get; init; }
    public IReadOnlyList<GdLogEntry> Log { get; init; } = [];
    public int PhaseVersion { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }

    public GdSeatView? Me => MySeat >= 0 ? Seats[MySeat] : null;
    public bool MyTurn => MySeat >= 0 && Phase == GdPhase.Playing && CurrentSeat == MySeat;
    public bool Leading => MyTurn && LastCombo is null;
}

/// <summary>A four-seat Guandan room: partners sit opposite (seats 0 and 2 against 1 and 3).</summary>
public sealed class GdRoom : Room
{
    static readonly TimeSpan BotTurnDelay = TimeSpan.FromMilliseconds(1000);
    static readonly TimeSpan RoundOverAutoReady = TimeSpan.FromSeconds(45);

    GdGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _matchStartedAt;
    bool _matchArchived;

    public GdRoom(string code, GdRoomSettings settings) : base(code, GdGame.Players)
    {
        Settings = settings;
    }

    public override string GameKey => "guandan";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public GdRoomSettings Settings { get; }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: GdPhase.MatchOver }; }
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
        _game = new GdGame(new GdSettings { TargetLevel = Settings.TargetLevel });
        _game.StartMatch();
        _matchStartedAt = DateTime.UtcNow;
        CountMatch();
        _matchArchived = false;
        _lastPhaseVersion = -1;
    }

    /// <summary>Queues the match for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: GdPhase.MatchOver, Winner: int winner } g || _matchArchived) return;
        _matchArchived = true;
        // Saved like Xiangqi: Result 1 when team 0 (seats 0 and 2) won, 2 when team 1 won; Side = team.
        var players = Enumerable.Range(0, GdGame.Players).Select(seat => new FinishedPlayer(
            seat, (byte)GdGame.TeamOf(seat), Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null)).ToList();
        string details = JsonSerializer.Serialize(new
        {
            target = Settings.TargetLevel, level = Settings.BotLevel.ToString(), levels = g.Levels,
        });
        Archive.Save(new FinishedGame(
            GameType.Guandan, Code, _matchStartedAt, DateTime.UtcNow,
            Result: (byte)(winner + 1), Reason: 0, g.RoundNumber, Moves: null, details, players, BookMoves: []));
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: GdPhase.MatchOver } || Array.FindIndex(Seats, s => s.PlayerId == playerId) < 0) return false;
            NewMatch();
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, GdAction action)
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
    public GdAction? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is not { Phase: GdPhase.Playing } g || seat < 0 || g.CurrentSeat != seat) return null;
            return GdBot.Decide(g, seat, GdLevel.Difficult, new Random(1));   // the same answer when asked again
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
        bool timedOut = Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds;

        switch (g.Phase)
        {
            case GdPhase.Tribute:
                for (int s = 0; s < GdGame.Players && g.Phase == GdPhase.Tribute; s++)
                {
                    if (g.PendingReturn(s) is null) continue;
                    if (IsBotControlled(s, now) ? elapsed >= BotTurnDelay : timedOut)
                        changed |= g.Apply(s, IsBotControlled(s, now) ? GdBot.Decide(g, s, Settings.BotLevel) : g.AutoAction(s));
                }
                break;
            case GdPhase.Playing:
            {
                int s = g.CurrentSeat;
                if (IsBotControlled(s, now))
                {
                    if (elapsed >= BotTurnDelay) changed = g.Apply(s, GdBot.Decide(g, s, Settings.BotLevel));
                }
                else if (timedOut) changed = g.Apply(s, g.AutoAction(s));
                break;
            }
            case GdPhase.RoundOver:
                for (int s = 0; s < GdGame.Players && g.Phase == GdPhase.RoundOver; s++)
                {
                    if (g.Ready[s]) continue;
                    bool auto = IsBotControlled(s, now) || IsAway(s) || elapsed >= RoundOverAutoReady;
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new GdAction(GdActionType.Ready));
                }
                break;
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    void SyncPhaseClock(GdGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public GdView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new GdView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobbySeats };

            bool reveal = g.Phase is GdPhase.RoundOver or GdPhase.MatchOver;
            var seats = new GdSeatView[GdGame.Players];
            for (int s = 0; s < GdGame.Players; s++)
            {
                IReadOnlyList<int>? hand = s == me ? g.Hands[s].ToList()
                    : reveal && g.LastResult is { } r ? r.Hands[s] : null;
                int place = g.FinishOrder.Contains(s) ? g.FinishOrder.ToList().IndexOf(s) + 1 : 0;
                seats[s] = new GdSeatView(s, Seats[s].Name, Seats[s].IsBot, Seats[s].BotIndex, Seats[s].Connected, IsAway(s),
                    g.Hands[s].Count, hand, g.Phase == GdPhase.Playing ? g.Trick[s] : null, place, g.Ready[s]);
            }

            var now = Clock();
            SyncPhaseClock(g, now);
            double total = 0;
            if (me >= 0)
            {
                if ((g.Phase == GdPhase.Playing && g.CurrentSeat == me) || g.PendingReturn(me) is not null)
                    total = Settings.TurnSeconds;
                else if (g.Phase == GdPhase.RoundOver && !g.Ready[me])
                    total = RoundOverAutoReady.TotalSeconds;
            }
            double? left = total > 0 ? Math.Max(0, total - (now - _phaseStart).TotalSeconds) : null;

            return new GdView
            {
                Code = Code,
                MySeat = me,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobbySeats,
                Phase = g.Phase,
                RoundNumber = g.RoundNumber,
                Levels = (int[])g.Levels.Clone(),
                DeclarerTeam = g.DeclarerTeam,
                Level = g.Level,
                CurrentSeat = g.CurrentSeat,
                Seats = seats,
                LastCombo = g.Phase == GdPhase.Playing ? g.LastCombo : null,
                LastSeat = g.LastSeat,
                Tributes = g.Tributes.ToList(),
                AntiTribute = g.AntiTribute,
                MyReturn = me >= 0 ? g.PendingReturn(me) : null,
                ReturnChoices = me >= 0 && g.PendingReturn(me) is not null ? g.ReturnChoices(me) : [],
                Result = g.LastResult,
                Winner = g.Winner,
                Log = g.Log.TakeLast(10).ToList(),
                PhaseVersion = g.PhaseVersion,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
