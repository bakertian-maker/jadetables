using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Tractor;

public sealed class TrRoomSettings
{
    /// <summary>The match ends when a team goes past this level (6 short, 10 medium, 14 = past A, the full game).</summary>
    public int TargetLevel { get; set; } = 6;
    /// <summary>Seconds a player has to act; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill empty seats with computer players and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    public TrLevel BotLevel { get; set; } = TrLevel.Medium;
}

/// <summary>One seat as a viewer sees it. <paramref name="Hand"/> is filled in only for the viewer.</summary>
public sealed record TrSeatView(
    int Seat, string Name, bool IsBot, int BotIndex, bool Connected, bool Away,
    int CardCount, IReadOnlyList<int>? Hand, IReadOnlyList<int>? Played, bool Ready);

public sealed class TrView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required TrRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public TrPhase Phase { get; init; }
    public int DealNumber { get; init; }
    public int CurrentSeat { get; init; } = -1;
    public IReadOnlyList<TrSeatView> Seats { get; init; } = [];
    public int[] Levels { get; init; } = [2, 2];
    public int Dealer { get; init; } = -1;
    public int DeclarerTeam { get; init; } = -1;
    public int TrumpLevel { get; init; } = 2;
    /// <summary>Trump suit once bidding is over (−1 no-trump); during bidding, the declared suit so far (or null).</summary>
    public int? TrumpSuit { get; init; }
    public TrTrump Trump { get; init; } = new(2, -1);
    public TrDeclaration? Declaration { get; init; }
    public IReadOnlyList<TrDeclaration> MyDeclareOptions { get; init; } = [];
    public int DefenderPoints { get; init; }
    public int TrickNumber { get; init; }
    /// <summary>When the current trick is empty: the trick just finished, shown until the next lead.</summary>
    public IReadOnlyList<TrTrickPlay> LastTrick { get; init; } = [];
    public int LastTrickWinner { get; init; } = -1;
    public int TrickLeader { get; init; } = -1;
    public IReadOnlyList<int>? LedCards { get; init; }
    /// <summary>The buried cards: for the dealer during play, and for everyone after the deal.</summary>
    public IReadOnlyList<int> Kitty { get; init; } = [];
    public TrDealResult? Result { get; init; }
    public int? Winner { get; init; }
    public IReadOnlyList<TrLogEntry> Log { get; init; } = [];
    public int PhaseVersion { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }

    public TrSeatView? Me => MySeat >= 0 ? Seats[MySeat] : null;
    public bool MyTurn => MySeat >= 0 && CurrentSeat == MySeat && Phase is TrPhase.Bidding or TrPhase.Burying or TrPhase.Playing;
    public bool Leading => MyTurn && Phase == TrPhase.Playing && LedCards is null;
}

/// <summary>A four-seat Tractor room: seats 0 and 2 against 1 and 3.</summary>
public sealed class TrRoom : Room
{
    static readonly TimeSpan BotBidDelay = TimeSpan.FromMilliseconds(700);
    static readonly TimeSpan BotBuryDelay = TimeSpan.FromMilliseconds(1500);
    static readonly TimeSpan BotPlayDelay = TimeSpan.FromMilliseconds(900);
    /// <summary>A finished trick stays on the table this long before a computer leads the next one.</summary>
    static readonly TimeSpan TrickPause = TimeSpan.FromMilliseconds(1600);
    static readonly TimeSpan DealOverAutoReady = TimeSpan.FromSeconds(60);

    TrGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _matchStartedAt;
    bool _matchArchived;

    public TrRoom(string code, TrRoomSettings settings) : base(code, TrGame.Players)
    {
        Settings = settings;
    }

    public override string GameKey => "tractor";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public TrRoomSettings Settings { get; }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: TrPhase.MatchOver }; }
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
        _game = new TrGame(new TrSettings { TargetLevel = Settings.TargetLevel });
        _game.StartMatch();
        _matchStartedAt = DateTime.UtcNow;
        CountMatch();
        _matchArchived = false;
        _lastPhaseVersion = -1;
    }

    /// <summary>Queues the match for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: TrPhase.MatchOver, Winner: int winner } g || _matchArchived) return;
        _matchArchived = true;
        var players = Enumerable.Range(0, TrGame.Players).Select(seat => new FinishedPlayer(
            seat, (byte)TrGame.TeamOf(seat), Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null)).ToList();
        string details = JsonSerializer.Serialize(new { target = Settings.TargetLevel, levels = g.Levels, level = Settings.BotLevel.ToString() });
        // Result: 1 team 0 (seats 0, 2) won, 2 team 1 won. Side: the team.
        Archive.Save(new FinishedGame(
            GameType.Tractor, Code, _matchStartedAt, DateTime.UtcNow,
            Result: (byte)(winner + 1), Reason: 0, g.DealNumber, Moves: null, details, players, BookMoves: []));
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: TrPhase.MatchOver } || Array.FindIndex(Seats, s => s.PlayerId == playerId) < 0) return false;
            NewMatch();
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, TrAction action)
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

    /// <summary>What the best computer player would play or bury in this player's place, then other plays that are allowed. Null when it isn't their turn.</summary>
    public IReadOnlyList<IReadOnlyList<int>>? Hints(string playerId)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (_game is not { Phase: TrPhase.Playing or TrPhase.Burying } g || seat < 0 || g.CurrentSeat != seat) return null;
            return TrBot.Hints(g, seat);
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
            case TrPhase.Bidding or TrPhase.Burying or TrPhase.Playing:
            {
                int s = g.CurrentSeat;
                var delay = g.Phase switch
                {
                    TrPhase.Bidding => BotBidDelay,
                    TrPhase.Burying => BotBuryDelay,
                    _ => g.CurrentTrick.Count == 0 && g.TrickNumber > 0 ? TrickPause : BotPlayDelay,
                };
                if (IsBotControlled(s, now))
                {
                    if (elapsed >= delay) changed = g.Apply(s, TrBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : TrLevel.Medium));
                }
                else if (Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds * (g.Phase == TrPhase.Burying ? 3 : 1))
                    changed = g.Apply(s, g.AutoAction(s));
                break;
            }
            case TrPhase.DealOver:
                for (int s = 0; s < TrGame.Players && g.Phase == TrPhase.DealOver; s++)
                {
                    if (g.Ready[s]) continue;
                    bool auto = IsBotControlled(s, now) || IsAway(s) || elapsed >= DealOverAutoReady;
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new TrAction(TrActionType.Ready));
                }
                break;
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    void SyncPhaseClock(TrGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public TrView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new TrView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobbySeats };

            var trick = g.CurrentTrick;
            var seats = new TrSeatView[TrGame.Players];
            for (int s = 0; s < TrGame.Players; s++)
            {
                var played = trick.FirstOrDefault(p => p.Seat == s)?.Cards;
                seats[s] = new TrSeatView(s, Seats[s].Name, Seats[s].IsBot, Seats[s].BotIndex, Seats[s].Connected, IsAway(s),
                    g.Hands[s].Count, s == me ? g.Hands[s].ToList() : null, played, g.Ready[s]);
            }

            var now = Clock();
            SyncPhaseClock(g, now);
            double total = 0;
            if (me >= 0)
            {
                if (g.Phase is TrPhase.Bidding or TrPhase.Playing && g.CurrentSeat == me) total = Settings.TurnSeconds;
                else if (g.Phase == TrPhase.Burying && g.CurrentSeat == me) total = Settings.TurnSeconds * 3;
                else if (g.Phase == TrPhase.DealOver && !g.Ready[me]) total = DealOverAutoReady.TotalSeconds;
            }
            double? left = total > 0 ? Math.Max(0, total - (now - _phaseStart).TotalSeconds) : null;
            bool bidding = g.Phase == TrPhase.Bidding;
            bool showKitty = g.Phase is TrPhase.DealOver or TrPhase.MatchOver || (me >= 0 && me == g.Dealer && g.Phase == TrPhase.Playing);

            return new TrView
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
                Levels = (int[])g.Levels.Clone(),
                Dealer = g.Dealer,
                DeclarerTeam = g.DeclarerTeam,
                TrumpLevel = g.TrumpLevel,
                TrumpSuit = bidding ? g.Declaration?.Suit : g.Trump.Suit,
                Trump = g.Trump,
                Declaration = g.Declaration,
                MyDeclareOptions = me >= 0 && bidding && g.CurrentSeat == me ? g.DeclareOptions(me) : [],
                DefenderPoints = g.DefenderPoints,
                TrickNumber = g.TrickNumber,
                LastTrick = trick.Count == 0 ? g.LastTrick : [],
                LastTrickWinner = g.LastTrickWinner,
                TrickLeader = g.TrickLeader(),
                LedCards = trick.Count > 0 ? trick[0].Cards : null,
                Kitty = showKitty ? (g.Phase is TrPhase.DealOver or TrPhase.MatchOver && g.LastResult is { } r ? r.Kitty : g.Kitty.ToList()) : [],
                Result = g.LastResult,
                Winner = g.Winner,
                Log = g.Log.TakeLast(12).ToList(),
                PhaseVersion = g.PhaseVersion,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
