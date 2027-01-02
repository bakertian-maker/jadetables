using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Mahjong;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Sichuan;

public sealed class ScRoomSettings
{
    public int MaxFan { get; set; } = 4;
    public int Hands { get; set; } = 4;
    /// <summary>Seconds a player has to discard; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill empty seats with bots and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>How well the computer players play.</summary>
    public MjLevel BotLevel { get; set; } = MjLevel.Medium;

    public int ClaimSeconds => TurnSeconds == 0 ? 20 : 10;
    public int ChooseSeconds => TurnSeconds == 0 ? 30 : 15;
}

/// <param name="Missing">The suit this player declared missing; -1 while hidden (others still choosing).</param>
/// <param name="ChoseMissing">True once this player has declared (shown while the others are still choosing).</param>
/// <param name="WinOrder">0 while still playing; 1, 2 or 3 once they have won.</param>
public sealed record ScSeatView(
    int Seat, string Name, bool IsBot, bool Connected, bool Away, bool IsDealer, int Score,
    int HandCount, IReadOnlyList<int>? Hand, IReadOnlyList<Meld> Melds, IReadOnlyList<DiscardTile> Discards,
    bool Ready, int BotIndex, int Missing, bool ChoseMissing, int WinOrder, int WinTile);

public sealed class ScView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required ScRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public ScPhase Phase { get; init; }
    public int CurrentSeat { get; init; }
    public int Dealer { get; init; }
    public int HandNumber { get; init; }
    public int WallCount { get; init; }
    public IReadOnlyList<ScSeatView> Seats { get; init; } = [];
    public int LastDiscard { get; init; } = -1;
    public int LastDiscarder { get; init; } = -1;
    public int? DrawnTile { get; init; }
    public ScTurnOptions? Turn { get; init; }
    public ScClaimOptions? Claim { get; init; }
    /// <summary>What my ready hand waits for, and while I choose a discard, what each one would leave me waiting for.</summary>
    public IReadOnlyList<MjWait> Waits { get; init; } = [];
    public IReadOnlyDictionary<int, IReadOnlyList<MjWait>>? WaitsAfter { get; init; }
    public bool Responded { get; init; }
    /// <summary>Wins so far in this hand (blood battle: play goes on after them).</summary>
    public IReadOnlyList<ScWin> Wins { get; init; } = [];
    public ScHandResult? Result { get; init; }
    public IReadOnlyList<ScLogEntry> Log { get; init; } = [];
    public int PhaseVersion { get; init; }
    /// <summary>Seconds left for the player who must act now (null if no limit).</summary>
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }
}

public sealed class ScRoom : Room
{
    static readonly TimeSpan BotTurnDelay = TimeSpan.FromMilliseconds(900);
    static readonly TimeSpan BotClaimDelay = TimeSpan.FromMilliseconds(700);
    static readonly TimeSpan BotChooseDelay = TimeSpan.FromMilliseconds(1200);
    static readonly TimeSpan HandOverAutoReady = TimeSpan.FromSeconds(45);

    ScGame? _game;
    int _lastPhaseVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _matchStartedAt;
    bool _matchArchived;

    public ScRoom(string code, ScRoomSettings settings) : base(code, 4)
    {
        Settings = settings;
    }

    public override string GameKey => "sichuan";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public ScRoomSettings Settings { get; }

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
        _game = new ScGame(new ScSettings { MaxFan = Settings.MaxFan, Hands = Settings.Hands });
        _game.StartMatch();
        _matchStartedAt = DateTime.UtcNow;
        CountMatch();
        _matchArchived = false;
        _lastPhaseVersion = -1;
    }

    /// <summary>Queues the match for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { Phase: ScPhase.MatchOver } g || _matchArchived) return;
        _matchArchived = true;
        var players = Enumerable.Range(0, 4).Select(seat => new FinishedPlayer(
            seat, null, Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, g.Players[seat].Score)).ToList();
        string details = JsonSerializer.Serialize(new { maxFan = Settings.MaxFan, hands = Settings.Hands, botLevel = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(
            GameType.Sichuan, Code, _matchStartedAt, DateTime.UtcNow,
            Result: 1, Reason: 0, g.HandNumber, Moves: null, details, players, BookMoves: []));
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { Phase: ScPhase.MatchOver }; }
    }

    public bool PlayAgain(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { Phase: ScPhase.MatchOver } || playerId != HostId) return false;
            NewMatch();
        }
        NotifyChanged();
        return true;
    }

    public bool Act(string playerId, ScAction action)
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
            if (_game is not { Phase: ScPhase.Turn } || _game.CurrentSeat != seat) return null;
            return ScBot.SuggestDiscard(_game, seat);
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
            case ScPhase.ChooseMissing:
            {
                bool timedOut = elapsed.TotalSeconds >= Settings.ChooseSeconds;
                for (int s = 0; s < 4 && g.Phase == ScPhase.ChooseMissing; s++)
                {
                    if (g.Players[s].Missing >= 0) continue;
                    bool auto = IsBotControlled(s, now) ? elapsed >= BotChooseDelay : timedOut;
                    if (auto) changed |= g.Apply(s, ScBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : MjLevel.Difficult));
                }
                break;
            }
            case ScPhase.Turn:
            {
                int s = g.CurrentSeat;
                if (IsBotControlled(s, now))
                {
                    if (elapsed >= BotTurnDelay) changed = g.Apply(s, ScBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : MjLevel.Difficult));
                }
                else if (Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds)
                    changed = g.Apply(s, g.AutoAction(s));
                break;
            }
            case ScPhase.Claim or ScPhase.RobKong:
            {
                var pending = g.PendingClaimSeats().ToList();
                bool timedOut = elapsed.TotalSeconds >= Settings.ClaimSeconds;
                if (elapsed < BotClaimDelay) break;
                foreach (var s in pending)
                {
                    if (g.Phase is not (ScPhase.Claim or ScPhase.RobKong)) break;
                    if (IsBotControlled(s, now)) changed |= g.Apply(s, ScBot.Decide(g, s, Seats[s].IsBot ? Settings.BotLevel : MjLevel.Difficult));
                    else if (timedOut) changed |= g.Apply(s, g.AutoAction(s));
                }
                break;
            }
            case ScPhase.HandOver:
            {
                for (int s = 0; s < 4 && g.Phase == ScPhase.HandOver; s++)
                {
                    if (g.Ready[s]) continue;
                    bool auto = IsBotControlled(s, now) || IsAway(s) || elapsed >= HandOverAutoReady;
                    if (auto && elapsed >= TimeSpan.FromSeconds(1.5)) changed |= g.Apply(s, new ScAction(ScActionType.Ready));
                }
                break;
            }
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    /// <summary>Starts the clock for a new phase the first time anyone sees it (a tick or a view).</summary>
    void SyncPhaseClock(ScGame g, DateTime now)
    {
        if (g.PhaseVersion == _lastPhaseVersion) return;
        _lastPhaseVersion = g.PhaseVersion;
        _phaseStart = now;
    }

    public ScView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            var lobbySeats = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new ScView { Code = Code, MySeat = me, IsHost = playerId == HostId, Started = false, Settings = Settings, LobbySeats = lobbySeats };

            bool reveal = g.Phase is ScPhase.HandOver or ScPhase.MatchOver;
            bool missingPublic = g.AllChoseMissing;
            var seats = new ScSeatView[4];
            for (int s = 0; s < 4; s++)
            {
                var p = g.Players[s];
                // Your own hand; a winner's hand (shown face up, as at the table); everyone's once the hand is over.
                IReadOnlyList<int>? hand = s == me || !p.Active ? p.Hand.ToList()
                    : reveal && g.LastResult is { } r ? r.Hands[s] : null;
                int winTile = g.Wins.FirstOrDefault(w => w.Winner == s)?.Tile ?? -1;
                seats[s] = new ScSeatView(s, Seats[s].Name, Seats[s].IsBot, Seats[s].Connected, IsAway(s),
                    g.Dealer == s, p.Score, p.Hand.Count, hand, p.Melds.ToList(),
                    p.Discards.Select(d => new DiscardTile(d.Tile) { Claimed = d.Claimed }).ToList(), g.Ready[s], Seats[s].BotIndex,
                    missingPublic || s == me ? p.Missing : -1, p.Missing >= 0, p.WinOrder, winTile);
            }

            SyncPhaseClock(g, DateTime.UtcNow);
            double? left = null;
            double total = 0;
            var elapsed = (DateTime.UtcNow - _phaseStart).TotalSeconds;
            if (me >= 0)
            {
                if (g.Phase == ScPhase.ChooseMissing && g.Players[me].Missing < 0)
                    total = Settings.ChooseSeconds;
                else if (g.Phase == ScPhase.Turn && g.CurrentSeat == me && Settings.TurnSeconds > 0)
                    total = Settings.TurnSeconds;
                else if (g.GetClaimOptions(me) is not null)
                    total = Settings.ClaimSeconds;
                else if (g.Phase == ScPhase.HandOver && !g.Ready[me])
                    total = HandOverAutoReady.TotalSeconds;
                if (total > 0) left = Math.Max(0, total - elapsed);
            }

            var waits = me >= 0 && g.Phase is ScPhase.Turn or ScPhase.Claim or ScPhase.RobKong && g.Players[me].Active ? g.WaitsOf(me) : null;

            return new ScView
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
                HandNumber = g.HandNumber,
                WallCount = g.WallCount,
                Seats = seats,
                LastDiscard = g.LastDiscard,
                LastDiscarder = g.LastDiscarder,
                DrawnTile = me >= 0 && g.CurrentSeat == me ? g.DrawnTile : null,
                Turn = me >= 0 ? g.GetTurnOptions(me) : null,
                Claim = me >= 0 ? g.GetClaimOptions(me) : null,
                Waits = waits?.Now() ?? [],
                WaitsAfter = waits?.AfterDiscard(),
                Responded = me >= 0 && g.HasResponded(me),
                Wins = g.Wins.ToList(),
                Result = g.LastResult,
                Log = g.Log.TakeLast(8).ToList(),
                PhaseVersion = g.PhaseVersion,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
