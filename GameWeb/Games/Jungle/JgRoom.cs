using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Jungle;

public sealed class JgRoomSettings
{
    /// <summary>Seconds per move; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill the other seat with the computer and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>How well the computer plays, if it takes a seat.</summary>
    public JgLevel BotLevel { get; set; } = JgLevel.Medium;
    /// <summary>For a game against the computer: the player's side (null: at random).</summary>
    public JgSide? PlayerSide { get; set; }
}

public sealed class JgView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    /// <summary>Null if I'm watching.</summary>
    public JgSide? MySide { get; init; }
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required JgRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public sbyte[] Board { get; init; } = [];
    /// <summary>My moves, by the square they start from. Only on my turn.</summary>
    public IReadOnlyDictionary<int, List<int>> Moves { get; init; } = new Dictionary<int, List<int>>();
    public JgSide ToMove { get; init; }
    public bool MyTurn { get; init; }
    public JgMove? LastMove { get; init; }
    /// <summary>What the last move captured, or 0.</summary>
    public int LastCaptured { get; init; }
    public IReadOnlyList<int> Captured { get; init; } = [];
    public int MoveCount { get; init; }
    /// <summary>Half-moves left before the game is drawn for lack of captures.</summary>
    public int MovesToDraw { get; init; }
    public bool IsOver { get; init; }
    public JgSide? Winner { get; init; }
    public JgEnd End { get; init; }
    // By side: 0 Red, 1 Blue.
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

/// <summary>A two-seat Jungle Chess room. Sides are drawn at random and swap on a rematch.</summary>
public sealed class JgRoom : Room
{
    static readonly TimeSpan BotMoveDelay = TimeSpan.FromMilliseconds(800);

    JgGame? _game;
    int _gameNumber;
    (int Game, int Version, JgMove Move)? _hint;
    int _redSeat;
    int _lastVersion = -1;
    DateTime _moveStart = DateTime.UtcNow;
    DateTime _startedAt;
    bool _archived;

    public JgRoom(string code, JgRoomSettings settings) : base(code, 2)
    {
        Settings = settings;
    }

    public override string GameKey => "jungle-chess";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public JgRoomSettings Settings { get; }

    JgSide SideOfSeat(int seat) => seat == _redSeat ? JgSide.Red : JgSide.Blue;
    int SeatOfSide(JgSide side) => side == JgSide.Red ? _redSeat : 1 - _redSeat;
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
        _redSeat = Settings.PlayerSide is JgSide side && human >= 0 ? (side == JgSide.Red ? human : 1 - human) : Random.Shared.Next(2);
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        _gameNumber++;
        _game = new JgGame();
        _startedAt = DateTime.UtcNow;
        CountMatch();
        _archived = false;
        _lastVersion = -1;
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { IsOver: true }; }
    }

    bool Do(string playerId, Func<JgGame, JgSide, bool> action)
    {
        bool ok;
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is null || seat < 0) return false;
            ok = action(_game, SideOfSeat(seat));
            if (ok) ArchiveIfOver();
        }
        if (ok) NotifyChanged();
        return ok;
    }

    public bool Play(string playerId, JgMove move) => Do(playerId, (g, side) => g.Play(side, move));

    public bool Resign(string playerId) => Do(playerId, (g, side) => g.Resign(side) && NoteResign(playerId));

    /// <summary>The move the Difficult computer would play for this player, or null if it isn't their turn. Asked again, the answer stays the same.</summary>
    public JgMove? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is not { IsOver: false } g || seat < 0 || g.ToMove != SideOfSeat(seat)) return null;
            if (_hint is not { } h || h.Game != _gameNumber || h.Version != g.Version)
                _hint = h = (_gameNumber, g.Version, JgBot.ChooseMove(g, JgLevel.Difficult));
            return h.Move;
        }
    }

    public bool Rematch(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { IsOver: true } || SeatOf(playerId) < 0) return false;
            _redSeat = 1 - _redSeat;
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
        // Side: 0 Red, 1 Blue. Result: 1 Red wins, 2 Blue wins, 3 draw.
        var players = Enumerable.Range(0, 2).Select(seat => new FinishedPlayer(
            seat, (byte)SideOfSeat(seat), Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null)).ToList();
        byte result = g.Winner is JgSide winner ? (byte)(1 + (int)winner) : (byte)3;
        string details = JsonSerializer.Serialize(new { turnSeconds = Settings.TurnSeconds, botLevel = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(GameType.Jungle, Code, _startedAt, DateTime.UtcNow,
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
        int seat = SeatOfSide(g.ToMove);
        bool bot = IsBotControlled(seat, now);
        bool timedOut = !bot && Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds;
        if (!(bot && elapsed >= BotMoveDelay) && !timedOut) return false;
        // A computer seat plays at the room's level; a player who has left or run out of time gets a Medium move.
        var level = Seats[seat].IsBot ? Settings.BotLevel : JgLevel.Medium;
        bool changed = g.Play(g.ToMove, JgBot.ChooseMove(g, level));
        if (changed) ArchiveIfOver();
        return changed;
    }

    public JgView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = SeatOf(playerId);
            var lobby = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new JgView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobby };

            JgSide? mySide = me >= 0 ? SideOfSeat(me) : null;
            bool myTurn = !g.IsOver && mySide == g.ToMove;
            var seats = new[] { SeatOfSide(JgSide.Red), SeatOfSide(JgSide.Blue) };

            var now = Clock();
            if (g.Version != _lastVersion)
            {
                _lastVersion = g.Version;
                _moveStart = now;
            }
            double total = myTurn ? Settings.TurnSeconds : 0;
            double? left = total > 0 ? Math.Max(0, total - (now - _moveStart).TotalSeconds) : null;

            return new JgView
            {
                Code = Code,
                MySeat = me,
                MySide = mySide,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobby,
                Board = g.Board.ToArray(),
                Moves = myTurn ? g.LegalMoves().GroupBy(m => m.From).ToDictionary(x => x.Key, x => x.Select(m => m.To).ToList()) : [],
                ToMove = g.ToMove,
                MyTurn = myTurn,
                LastMove = g.LastMove,
                LastCaptured = g is { LastMove: not null, SinceProgress: 0 } ? g.Captured[^1] : 0,
                Captured = [.. g.Captured],
                MoveCount = g.MoveCount,
                MovesToDraw = JgGame.NoProgressLimit - g.SinceProgress,
                IsOver = g.IsOver,
                Winner = g.Winner,
                End = g.End,
                Names = [.. seats.Select(s => Seats[s].Name)],
                IsBot = [.. seats.Select(s => Seats[s].IsBot)],
                BotIndex = [.. seats.Select(s => Seats[s].BotIndex)],
                Away = [.. seats.Select(s => IsAway(s))],
                Version = g.Version,
                GameNumber = _gameNumber,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
