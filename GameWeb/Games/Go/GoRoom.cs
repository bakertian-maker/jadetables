using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Go;

public sealed class GoRoomSettings
{
    public int Size { get; set; } = 9;
    public double Komi { get; set; } = 7.5;
    /// <summary>Black stones placed first (0 or 2–9); komi is then 0.5.</summary>
    public int Handicap { get; set; }
    /// <summary>Seconds per move; 0 = no limit.</summary>
    public int TurnSeconds { get; set; }
    /// <summary>Fill the other seat with the computer and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    public GoLevel BotLevel { get; set; } = GoLevel.Beginner;
    /// <summary>For a game against the computer: which colour the player takes (null: at random).</summary>
    public GoSide? PlayerSide { get; set; }

    public double EffectiveKomi => Handicap >= 2 ? 0.5 : Komi;
}

public sealed class GoView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public GoSide? MySide { get; init; }
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required GoRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public int Size { get; init; }
    /// <summary>0 empty, 1 Black, 2 White, by point (row * Size + col).</summary>
    public byte[] Board { get; init; } = [];
    public GoPhase Phase { get; init; }
    public GoSide ToMove { get; init; }
    public bool MyTurn { get; init; }
    public int? LastMove { get; init; }
    /// <summary>Who passed last, if the last move was a pass.</summary>
    public GoSide? LastPassBy { get; init; }
    public int MoveCount { get; init; }
    public int[] Captures { get; init; } = [0, 0];
    /// <summary>How many stones the last move took.</summary>
    public int LastCaptured { get; init; }
    public double Komi { get; init; }
    public int Handicap { get; init; }
    /// <summary>While counting and at the end: the stones marked dead.</summary>
    public IReadOnlySet<int> Dead { get; init; } = new HashSet<int>();
    public bool[] Accepted { get; init; } = new bool[2];
    /// <summary>While counting: the count as marked. At the end: the final count (if counted).</summary>
    public GoScore? Score { get; init; }
    /// <summary>The computer is still looking at which stones are dead.</summary>
    public bool Estimating { get; init; }
    public bool BotThinking { get; init; }
    /// <summary>The computer didn't agree to the dead stones as marked, so play went on.</summary>
    public bool BotDisagreed { get; init; }
    public bool IsOver { get; init; }
    public GoSide? Winner { get; init; }
    public GoEnd End { get; init; }
    /// <summary>Seat names by side (Black, White).</summary>
    public string[] Names { get; init; } = ["", ""];
    public bool[] IsBot { get; init; } = new bool[2];
    public int[] BotIndex { get; init; } = [-1, -1];
    public bool[] Away { get; init; } = new bool[2];
    public int Version { get; init; }
    /// <summary>Counts the games in this room, so that a rematch isn't taken for more of the same game.</summary>
    public int GameNumber { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }
}

/// <summary>
/// A two-seat Go room. The computer's moves, its count of dead stones and hints all run on the shared
/// GoEngine threads, never under the room lock. Colours are drawn at random (or chosen against the
/// computer) and swap on a rematch.
/// </summary>
public sealed class GoRoom : Room
{
    static readonly TimeSpan BotMinimumDelay = TimeSpan.FromMilliseconds(500);
    /// <summary>A player who doesn't answer while counting is taken to agree after this.</summary>
    static readonly TimeSpan CountingTimeout = TimeSpan.FromMinutes(3);

    GoGame? _game;
    int _gameNumber;
    (int Game, int Version, int? Move)? _hint;
    int _blackSeat;
    int _lastVersion = -1;
    DateTime _moveStart = DateTime.UtcNow;
    DateTime _startedAt;
    bool _archived;
    bool _botThinking;
    bool _estimating;
    HashSet<int>? _estimate;
    GoPhase _lastPhase;
    /// <summary>The computer didn't agree to the dead stones and play went on (shown until the next move).</summary>
    bool _botDisagreed;
    int _disagreedVersion;

    public GoRoom(string code, GoRoomSettings settings) : base(code, 2)
    {
        Settings = settings;
    }

    public override string GameKey => "go";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public GoRoomSettings Settings { get; }

    GoSide SideOfSeat(int seat) => seat == _blackSeat ? GoSide.Black : GoSide.White;
    int SeatOfSide(GoSide side) => side == GoSide.Black ? _blackSeat : 1 - _blackSeat;
    int SeatOf(string playerId) => Array.FindIndex(Seats, s => s.PlayerId == playerId);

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
        int human = Array.FindIndex(Seats, s => !s.IsBot);
        _blackSeat = Settings.PlayerSide is GoSide side && human >= 0
            ? (side == GoSide.Black ? human : 1 - human)
            : Random.Shared.Next(2);
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        _gameNumber++;
        _game = new GoGame(new GoSettings { Size = Settings.Size, Komi = Settings.EffectiveKomi, Handicap = Settings.Handicap });
        _startedAt = DateTime.UtcNow;
        CountMatch();
        _archived = false;
        _lastVersion = -1;
        _botThinking = false;
        _estimating = false;
        _estimate = null;
        _lastPhase = GoPhase.Playing;
        _botDisagreed = false;
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { IsOver: true }; }
    }

    bool Do(string playerId, Func<GoGame, GoSide, bool> action)
    {
        bool ok;
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is null || seat < 0) return false;
            ok = action(_game, SideOfSeat(seat));
            if (ok) AfterChange(_game);
        }
        if (ok) NotifyChanged();
        return ok;
    }

    public bool Play(string playerId, int point) => Do(playerId, (g, side) => g.Play(side, point));
    public bool Pass(string playerId) => Do(playerId, (g, side) => g.Pass(side));
    public bool Resign(string playerId) => Do(playerId, (g, side) => g.Resign(side) && NoteResign(playerId));
    public bool ToggleDead(string playerId, int point) => Do(playerId, (g, side) => !_estimating && g.ToggleDead(side, point));
    public bool Accept(string playerId) => Do(playerId, (g, side) => !_estimating && g.Accept(side));
    public bool Resume(string playerId) => Do(playerId, (g, side) => g.Resume(side));

    /// <summary>
    /// A good move for this player, worked out on the engine threads (null: none, or not their turn). It gets the
    /// Difficult computer's search but at most two seconds of it. Asked again, the answer stays the same.
    /// </summary>
    public async Task<int?> HintAsync(string playerId)
    {
        GoGame copy;
        int number, version;
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is not { Phase: GoPhase.Playing } g || seat < 0 || g.ToMove != SideOfSeat(seat)) return null;
            (number, version) = (_gameNumber, g.Version);
            if (_hint is { } h && h.Game == number && h.Version == version) return h.Move;
            copy = g.Clone();
        }
        var move = await GoEngine.Run(load =>
        {
            var limits = GoBot.Limits(GoLevel.Difficult, copy.Size, load);
            return GoBot.Hint(copy, limits with { Time = limits.Time / 3 });
        });
        lock (Sync) _hint = (number, version, move);
        return move;
    }

    public bool Rematch(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { IsOver: true } || SeatOf(playerId) < 0) return false;
            // With handicap the weaker player keeps Black; otherwise colours swap.
            if (Settings.Handicap < 2) _blackSeat = 1 - _blackSeat;
            NewGame();
        }
        NotifyChanged();
        return true;
    }

    /// <summary>After any change: start counting help when play has just ended, let the computer answer, save a finished game. Under the lock.</summary>
    void AfterChange(GoGame g)
    {
        if (g.Phase == GoPhase.Scoring && _lastPhase != GoPhase.Scoring) StartEstimate(g);
        else if (g.Phase == GoPhase.Scoring && !_estimating) BotsAnswerMarking(g);
        _lastPhase = g.Phase;
        ArchiveIfOver();
    }

    /// <summary>Play has ended: the computer works out which stones look dead, as a starting point for both players.</summary>
    void StartEstimate(GoGame g)
    {
        _estimating = true;
        _estimate = null;
        var copy = g.Clone();
        GoEngine.Run(load => GoBot.EstimateDead(copy, (int)(400 / load) + 100)).ContinueWith(t =>
        {
            NoteIfFailed(t);
            lock (Sync)
            {
                if (_game != g) return;
                _estimating = false;
                if (g.Phase != GoPhase.Scoring) return;
                _estimate = t.IsCompletedSuccessfully ? t.Result : [];
                g.SetDead(_estimate);
                BotsAnswerMarking(g);
                ArchiveIfOver();
            }
            NotifyChanged();
        }, TaskScheduler.Default);
    }

    /// <summary>
    /// The computer agrees to the marking unless it scores worse than by its own count; then it goes
    /// back to playing, to show the stones in question are alive (or dead). Under the lock.
    /// </summary>
    void BotsAnswerMarking(GoGame g)
    {
        var now = Clock();
        foreach (var side in new[] { GoSide.Black, GoSide.White })
        {
            if (g.Phase != GoPhase.Scoring) return;
            int seat = SeatOfSide(side);
            if (!Seats[seat].IsBot || g.HasAccepted(side)) continue;
            _estimate ??= [.. g.Dead];
            // While the player is still marking, wait until they agree (its own count it agrees to at once).
            if (!_estimate.SetEquals(g.Dead) && !g.HasAccepted(GoGame.Other(side))) continue;
            if (GoBot.AcceptsMarking(g, side, _estimate)) g.Accept(side);
            else if (g.Resume(side)) { _botDisagreed = true; _disagreedVersion = g.Version; }
            else g.Accept(side);
        }
        _lastPhase = g.Phase;
    }

    /// <summary>Queues the game for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { IsOver: true } g || _archived) return;
        _archived = true;
        var players = Enumerable.Range(0, 2).Select(seat => new FinishedPlayer(
            seat, (byte)SideOfSeat(seat), Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null)).ToList();
        // Result: 1 Black wins, 2 White wins. Side: 0 Black, 1 White.
        byte result = g.Winner switch { GoSide.Black => 1, GoSide.White => 2, _ => 3 };
        string details = JsonSerializer.Serialize(new
        {
            size = Settings.Size, komi = g.Komi, handicap = g.Handicap, margin = g.FinalScore?.Margin,
            turnSeconds = Settings.TurnSeconds, botLevel = Settings.BotLevel.ToString(),
        });
        Archive.Save(new FinishedGame(GameType.Go, Code, _startedAt, DateTime.UtcNow,
            result, (byte)g.End, g.History.Count, g.MovesText(), details, players, BookMoves: []));
    }

    protected override void Paused(TimeSpan pause) => _moveStart += pause;

    protected override bool Tick(DateTime now)
    {
        var g = _game;
        if (g is null || g.IsOver) return false;
        SyncClock(g, now);
        var elapsed = now - _moveStart;
        bool changed = false;
        if (g.Phase == GoPhase.Playing)
        {
            int seat = SeatOfSide(g.ToMove);
            bool bot = IsBotControlled(seat, now);
            bool timedOut = !bot && Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds;
            if (!_botThinking && ((bot && elapsed >= BotMinimumDelay) || timedOut))
            {
                // A computer seat plays at the room's level; a player who has left or run out of time gets a quick Beginner move.
                StartBotMove(g, Seats[seat].IsBot ? Settings.BotLevel : GoLevel.Beginner);
            }
        }
        else if (g.Phase == GoPhase.Scoring && !_estimating)
        {
            // Players who have left, or who don't answer for a while, are taken to agree.
            foreach (var side in new[] { GoSide.Black, GoSide.White })
            {
                int seat = SeatOfSide(side);
                if (g.Phase == GoPhase.Scoring && !g.HasAccepted(side) && (IsBotControlled(seat, now) || elapsed >= CountingTimeout))
                {
                    if (Seats[seat].IsBot) BotsAnswerMarking(g); else g.Accept(side);
                    changed = true;
                }
            }
            if (changed) AfterChange(g);
        }
        return changed;
    }

    void SyncClock(GoGame g, DateTime now)
    {
        if (g.Version == _lastVersion) return;
        _lastVersion = g.Version;
        _moveStart = now;
    }

    /// <summary>Searches on the engine threads, so a slow move never holds the room lock.</summary>
    void StartBotMove(GoGame g, GoLevel level)
    {
        _botThinking = true;
        var copy = g.Clone();
        int version = g.Version;
        var side = g.ToMove;
        GoEngine.Run(load => GoBot.Decide(copy, level, GoBot.Limits(level, copy.Size, load))).ContinueWith(t =>
        {
            NoteIfFailed(t);
            lock (Sync)
            {
                if (_game != g) return;
                _botThinking = false;
                if (!t.IsCompletedSuccessfully || g.Version != version || g.Phase != GoPhase.Playing || g.ToMove != side) return;
                var d = t.Result;
                bool ok = d.IsResign ? g.Resign(side) : d.IsPass ? g.Pass(side) : g.Play(side, d.Move) || g.Pass(side);
                if (ok) AfterChange(g);
            }
            NotifyChanged();
        }, TaskScheduler.Default);
    }

    public GoView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = SeatOf(playerId);
            var lobby = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new GoView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobby, Size = Settings.Size };

            GoSide? mySide = me >= 0 ? SideOfSeat(me) : null;
            bool myTurn = g.Phase == GoPhase.Playing && mySide == g.ToMove;
            var names = new string[2];
            var isBot = new bool[2];
            var botIndex = new int[2];
            var away = new bool[2];
            for (int seat = 0; seat < 2; seat++)
            {
                int s = (int)SideOfSeat(seat);
                names[s] = Seats[seat].Name;
                isBot[s] = Seats[seat].IsBot;
                botIndex[s] = Seats[seat].BotIndex;
                away[s] = IsAway(seat);
            }

            var now = Clock();
            SyncClock(g, now);
            double total = myTurn ? Settings.TurnSeconds : 0;
            double? left = total > 0 ? Math.Max(0, total - (now - _moveStart).TotalSeconds) : null;
            GoScore? score = g.Phase == GoPhase.Scoring && !_estimating ? g.Score() : g.FinalScore;

            return new GoView
            {
                Code = Code,
                MySeat = me,
                MySide = mySide,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobby,
                Size = g.Size,
                Board = g.BoardCopy(),
                Phase = g.Phase,
                ToMove = g.ToMove,
                MyTurn = myTurn,
                LastMove = g.LastMove,
                LastPassBy = g.LastWasPass ? GoGame.Other(g.ToMove) : null,
                MoveCount = g.History.Count,
                LastCaptured = g.LastCaptured,
                Captures = [g.Captures(GoSide.Black), g.Captures(GoSide.White)],
                Komi = g.Komi,
                Handicap = g.Handicap,
                Dead = new HashSet<int>(g.Dead),
                Accepted = [g.HasAccepted(GoSide.Black), g.HasAccepted(GoSide.White)],
                Score = score,
                Estimating = _estimating,
                BotThinking = _botThinking,
                BotDisagreed = _botDisagreed && g.Version == _disagreedVersion,
                IsOver = g.IsOver,
                Winner = g.Winner,
                End = g.End,
                Names = names,
                IsBot = isBot,
                BotIndex = botIndex,
                Away = away,
                Version = g.Version,
                GameNumber = _gameNumber,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }

    /// <summary>Test hook: the game being played.</summary>
    internal GoGame? Game => _game;
}
