using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.ChinesePoker;

public sealed class CpRoomSettings
{
    /// <summary>How many rounds make a match.</summary>
    public int Rounds { get; set; } = 5;
    /// <summary>Seconds everyone has to arrange their cards; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 90;
    /// <summary>May special 13-card hands be declared?</summary>
    public bool Specials { get; set; } = true;
    /// <summary>Fill empty seats with computer players and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    public CpLevel BotLevel { get; set; } = CpLevel.Medium;
}

/// <summary>One seat as a viewer sees it. What a player arranged stays hidden until the showdown.</summary>
public sealed record CpSeatView(int Seat, string Name, bool IsBot, int BotIndex, bool Connected, bool Away, bool Arranged, int Score, bool Ready);

public sealed class CpView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required CpRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public CpPhase Phase { get; init; }
    public int RoundNumber { get; init; }
    public IReadOnlyList<CpSeatView> Seats { get; init; } = [];
    /// <summary>My 13 cards; empty for someone watching.</summary>
    public IReadOnlyList<int> MyHand { get; init; } = [];
    /// <summary>The special hand I could declare.</summary>
    public CpSpecial MySpecial { get; init; }
    /// <summary>What I confirmed this round.</summary>
    public CpShown? MyShown { get; init; }
    /// <summary>My last complete arrangement, not confirmed yet (kept through a page reload).</summary>
    public CpLayout? MyDraft { get; init; }
    /// <summary>The round just played; null while everyone is arranging.</summary>
    public CpRoundResult? Result { get; init; }
    public IReadOnlyList<int> Winners { get; init; } = [];
    public int PhaseVersion { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }

    public CpSeatView? Me => MySeat >= 0 ? Seats[MySeat] : null;
    public bool Arranging => MySeat >= 0 && Phase == CpPhase.Arranging && MyShown is null;
}

/// <summary>A four-seat Chinese Poker room; everyone plays for themselves.</summary>
public sealed class CpRoom : Room
{
    static readonly TimeSpan ShowdownAutoReady = TimeSpan.FromSeconds(60);
    /// <summary>The computer players finish one after another; the last one after this long.</summary>
    static TimeSpan BotDelay(int seat) => TimeSpan.FromSeconds(2 + seat * 1.5);

    CpGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _matchStartedAt;
    bool _matchArchived;

    public CpRoom(string code, CpRoomSettings settings) : base(code, CpGame.Players)
    {
        Settings = settings;
    }

    public override string GameKey => "chinese-poker";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public CpRoomSettings Settings { get; }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: CpPhase.MatchOver }; }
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
        _game = new CpGame(new CpSettings { Rounds = Settings.Rounds, Specials = Settings.Specials });
        _game.StartMatch();
        _matchStartedAt = DateTime.UtcNow;
        CountMatch();
        _matchArchived = false;
        _lastPhaseVersion = -1;
    }

    /// <summary>Queues the match for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: CpPhase.MatchOver } g || _matchArchived) return;
        _matchArchived = true;
        // Saved like Mahjong: each player's final score; the place comes from the scores.
        var players = Enumerable.Range(0, CpGame.Players).Select(seat => new FinishedPlayer(
            seat, null, Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, g.Scores[seat])).ToList();
        string details = JsonSerializer.Serialize(new { rounds = Settings.Rounds, specials = Settings.Specials, level = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(
            GameType.ChinesePoker, Code, _matchStartedAt, DateTime.UtcNow,
            Result: 0, Reason: 0, g.RoundNumber, Moves: null, details, players, BookMoves: []));
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: CpPhase.MatchOver } || Array.FindIndex(Seats, s => s.PlayerId == playerId) < 0) return false;
            NewMatch();
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, CpAction action)
    {
        bool ok;
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is null || seat < 0) return false;
            ok = _game.Apply(seat, action);
            if (ok) ArchiveIfOver();
        }
        // A draft is nobody else's business.
        if (ok && action.Type != CpActionType.Draft) NotifyChanged();
        return ok;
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
            case CpPhase.Arranging:
                for (int s = 0; s < CpGame.Players && g.Phase == CpPhase.Arranging; s++)
                {
                    if (g.HasArranged(s)) continue;
                    if (Seats[s].IsBot)
                    {
                        ComputerActs();
                        if (elapsed >= BotDelay(s)) changed |= g.Apply(s, CpBot.Decide(g, s, Settings.BotLevel));
                    }
                    else if ((IsBotControlled(s, now) && elapsed >= BotDelay(s))
                             || (Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds))
                        changed |= g.Apply(s, g.AutoAction(s));
                }
                break;
            case CpPhase.Showdown:
                for (int s = 0; s < CpGame.Players && g.Phase == CpPhase.Showdown; s++)
                {
                    if (g.Ready[s]) continue;
                    bool auto = IsBotControlled(s, now) || IsAway(s) || elapsed >= ShowdownAutoReady;
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new CpAction(CpActionType.Ready));
                }
                break;
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    void SyncPhaseClock(CpGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public CpView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new CpView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobbySeats };

            var seats = Enumerable.Range(0, CpGame.Players).Select(s => new CpSeatView(
                s, Seats[s].Name, Seats[s].IsBot, Seats[s].BotIndex, Seats[s].Connected, IsAway(s),
                g.HasArranged(s), g.Scores[s], g.Ready[s])).ToList();

            var now = Clock();
            SyncPhaseClock(g, now);
            double total = 0;
            if (me >= 0)
            {
                if (g.Phase == CpPhase.Arranging && !g.HasArranged(me)) total = Settings.TurnSeconds;
                else if (g.Phase == CpPhase.Showdown && !g.Ready[me]) total = ShowdownAutoReady.TotalSeconds;
            }
            double? left = total > 0 ? Math.Max(0, total - (now - _phaseStart).TotalSeconds) : null;

            return new CpView
            {
                Code = Code,
                MySeat = me,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobbySeats,
                Phase = g.Phase,
                RoundNumber = g.RoundNumber,
                Seats = seats,
                MyHand = me >= 0 ? g.Hands[me].ToList() : [],
                MySpecial = me >= 0 ? g.Specials[me] : CpSpecial.None,
                MyShown = me >= 0 ? g.ShownBy(me) : null,
                MyDraft = me >= 0 ? g.DraftOf(me) : null,
                Result = g.Phase == CpPhase.Arranging ? null : g.LastResult,
                Winners = g.Winners,
                PhaseVersion = g.PhaseVersion,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
