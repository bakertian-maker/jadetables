using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Checkers;

public sealed class CcRoomSettings
{
    /// <summary>2, 3, 4 or 6.</summary>
    public int Players { get; set; } = 2;
    /// <summary>Seconds per move; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill the other seats with the computer and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>How well the computer plays, if it takes a seat.</summary>
    public CcLevel BotLevel { get; set; } = CcLevel.Medium;
}

/// <summary>One player at the board, in turn order.</summary>
public sealed record CcPlayerView(int Point, string Name, bool IsBot, int BotIndex, bool Away, int Home, int StepsLeft, int Place);

public sealed class CcView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    /// <summary>My place in the turn order, or null if I'm watching.</summary>
    public int? Me { get; init; }
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required CcRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    /// <summary>0 empty, or player + 1.</summary>
    public sbyte[] Board { get; init; } = [];
    /// <summary>My moves, by the hole they start from. Only on my turn.</summary>
    public IReadOnlyDictionary<int, List<int>> Moves { get; init; } = new Dictionary<int, List<int>>();
    public IReadOnlyList<CcPlayerView> Players { get; init; } = [];
    public int ToMove { get; init; }
    public bool MyTurn { get; init; }
    /// <summary>The last move's holes, in order.</summary>
    public IReadOnlyList<int> LastPath { get; init; } = [];
    public int MoveCount { get; init; }
    public bool IsOver { get; init; }
    public int? Winner { get; init; }
    public CcEnd End { get; init; }
    public int Version { get; init; }
    /// <summary>Counts the games in this room, so that a rematch isn't taken for more of the same game.</summary>
    public int GameNumber { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }
}

/// <summary>A Chinese Checkers room for 2, 3, 4 or 6. Who goes first is drawn at random and moves on one place each rematch.</summary>
public sealed class CcRoom : Room
{
    static readonly TimeSpan BotMoveDelay = TimeSpan.FromMilliseconds(900);
    /// <summary>About how long one hop takes on screen (see hopMarble in gameweb.ts).</summary>
    static readonly TimeSpan HopTime = TimeSpan.FromMilliseconds(190);

    CcGame? _game;
    int _gameNumber;
    (int Game, int Version, CcMove Move)? _hint;
    /// <summary>The seat that goes first; the others follow in order.</summary>
    int _firstSeat;
    int _lastVersion = -1;
    DateTime _moveStart = DateTime.UtcNow;
    DateTime _startedAt;
    bool _archived;

    public CcRoom(string code, CcRoomSettings settings) : base(code, settings.Players)
    {
        CcBoard.PointsFor(settings.Players);   // rejects any other number
        Settings = settings;
    }

    public override string GameKey => "chinese-checkers";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public CcRoomSettings Settings { get; }

    int PlayerOfSeat(int seat) => (seat - _firstSeat + Seats.Length) % Seats.Length;
    int SeatOfPlayer(int player) => (_firstSeat + player) % Seats.Length;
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
        _firstSeat = Random.Shared.Next(Seats.Length);
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        _gameNumber++;
        _game = new CcGame(Seats.Length);
        _startedAt = DateTime.UtcNow;
        CountMatch();
        _archived = false;
        _lastVersion = -1;
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { IsOver: true }; }
    }

    bool Do(string playerId, Func<CcGame, int, bool> action)
    {
        bool ok;
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is null || seat < 0) return false;
            ok = action(_game, PlayerOfSeat(seat));
            if (ok) ArchiveIfOver();
        }
        if (ok) NotifyChanged();
        return ok;
    }

    public bool Play(string playerId, CcMove move) => Do(playerId, (g, player) => g.Play(player, move));

    public bool Resign(string playerId) => Do(playerId, (g, player) => g.Resign(player) && NoteResign(playerId));

    /// <summary>The move the Difficult computer would play for this player, or null if it isn't their turn. Asked again, the answer stays the same.</summary>
    public CcMove? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is not { IsOver: false } g || seat < 0 || g.ToMove != PlayerOfSeat(seat)) return null;
            if (_hint is not { } h || h.Game != _gameNumber || h.Version != g.Version)
                _hint = h = (_gameNumber, g.Version, CcBot.ChooseMove(g, CcLevel.Difficult));
            return h.Move;
        }
    }

    public bool Rematch(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { IsOver: true } || SeatOf(playerId) < 0) return false;
            _firstSeat = (_firstSeat + 1) % Seats.Length;
            NewGame();
        }
        NotifyChanged();
        return true;
    }

    /// <summary>Queues the game for saving the first time it is seen finished. Call under the lock.</summary>
    void ArchiveIfOver()
    {
        if (_game is not { IsOver: true } g || _archived) return;
        _archived = true;
        var scores = g.Scores();
        // Two players: saved like Xiangqi, so the game is rated (side 0 went first; result 1 or 2 is the winner, 3 a draw).
        // More: each player's score gives the places, as in Mahjong.
        bool duel = g.Players == 2;
        var players = Enumerable.Range(0, Seats.Length).Select(seat => new FinishedPlayer(
            seat, duel ? (byte)PlayerOfSeat(seat) : null, Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, duel ? null : scores[PlayerOfSeat(seat)])).ToList();
        byte result = !duel ? (byte)0 : g.Winner is int winner ? (byte)(1 + winner) : (byte)3;
        string details = JsonSerializer.Serialize(new { players = g.Players, turnSeconds = Settings.TurnSeconds, botLevel = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(GameType.Checkers, Code, _startedAt, DateTime.UtcNow,
            result, (byte)g.End, g.MoveCount, g.MovesText(), details, players, BookMoves: []));
    }

    protected override void Paused(TimeSpan pause) => _moveStart += pause;

    protected override bool Tick(DateTime now)
    {
        var g = _game;
        if (g is null || g.IsOver) return false;
        if (g.Version != _lastVersion)
        {
            _lastVersion = g.Version;
            _moveStart = now;
        }
        var elapsed = now - _moveStart;
        int seat = SeatOfPlayer(g.ToMove);
        bool bot = IsBotControlled(seat, now);
        bool timedOut = !bot && Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds;
        // Let everybody see the last marble land before the next one sets off.
        var delay = BotMoveDelay + Math.Max(0, g.LastPath.Count - 3) * HopTime;
        if (!(bot && elapsed >= delay) && !timedOut) return false;
        // A computer seat plays at the room's level; a player who has left or run out of time gets a Medium move.
        var level = Seats[seat].IsBot ? Settings.BotLevel : CcLevel.Medium;
        bool changed = g.Play(g.ToMove, CcBot.ChooseMove(g, level));
        if (changed) ArchiveIfOver();
        return changed;
    }

    public CcView GetView(string playerId)
    {
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            var lobby = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new CcView { Code = Code, MySeat = seat, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobby };

            int? me = seat >= 0 ? PlayerOfSeat(seat) : null;
            bool myTurn = !g.IsOver && me == g.ToMove;
            var now = Clock();
            if (g.Version != _lastVersion)
            {
                _lastVersion = g.Version;
                _moveStart = now;
            }
            double total = myTurn ? Settings.TurnSeconds : 0;
            double? left = total > 0 ? Math.Max(0, total - (now - _moveStart).TotalSeconds) : null;
            var scores = g.Scores();

            return new CcView
            {
                Code = Code,
                MySeat = seat,
                Me = me,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobby,
                Board = g.Board.ToArray(),
                Moves = myTurn ? g.LegalMoves().GroupBy(m => m.From).ToDictionary(x => x.Key, x => x.Select(m => m.To).ToList()) : [],
                Players = [.. Enumerable.Range(0, g.Players).Select(p =>
                {
                    int at = SeatOfPlayer(p);
                    var s = Seats[at];
                    return new CcPlayerView(g.Points[p], s.Name, s.IsBot, s.BotIndex, IsAway(at), g.MarblesHome(p), g.StepsLeft(p),
                        1 + scores.Count(x => x > scores[p]));
                })],
                ToMove = g.ToMove,
                MyTurn = myTurn,
                LastPath = [.. g.LastPath],
                MoveCount = g.MoveCount,
                IsOver = g.IsOver,
                Winner = g.Winner,
                End = g.End,
                Version = g.Version,
                GameNumber = _gameNumber,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
