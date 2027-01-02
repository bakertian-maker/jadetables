using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Gomoku;

public sealed class GmRoomSettings
{
    /// <summary>Seconds per move; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill the other seat with the computer and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>How well the computer plays, if it takes a seat.</summary>
    public GmLevel BotLevel { get; set; } = GmLevel.Medium;
    /// <summary>For a game against the computer: which colour the player takes (null: at random).</summary>
    public GmSide? PlayerSide { get; set; }
}

public sealed class GmView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public GmSide? MySide { get; init; }
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required GmRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    /// <summary>0 empty, 1 Black, 2 White, by cell.</summary>
    public byte[] Board { get; init; } = [];
    public GmSide ToMove { get; init; }
    public bool MyTurn { get; init; }
    public int? LastMove { get; init; }
    public int MoveCount { get; init; }
    public bool IsOver { get; init; }
    public GmSide? Winner { get; init; }
    public GmEnd End { get; init; }
    public IReadOnlyList<int> WinningLine { get; init; } = [];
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

/// <summary>A two-seat Gomoku room. Colours are drawn at random and swap on a rematch.</summary>
public sealed class GmRoom : Room
{
    static readonly TimeSpan BotMoveDelay = TimeSpan.FromMilliseconds(600);

    GmGame? _game;
    int _gameNumber;
    (int Game, int Version, int Cell)? _hint;
    int _blackSeat;
    int _lastVersion = -1;
    DateTime _moveStart = DateTime.UtcNow;
    DateTime _startedAt;
    bool _archived;

    public GmRoom(string code, GmRoomSettings settings) : base(code, 2)
    {
        Settings = settings;
    }

    public override string GameKey => "gomoku";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public GmRoomSettings Settings { get; }

    GmSide SideOfSeat(int seat) => seat == _blackSeat ? GmSide.Black : GmSide.White;
    int SeatOfSide(GmSide side) => side == GmSide.Black ? _blackSeat : 1 - _blackSeat;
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
        // Against the computer the player may pick a colour; otherwise it's drawn.
        int human = Array.FindIndex(Seats, s => !s.IsBot);
        _blackSeat = Settings.PlayerSide is GmSide side && human >= 0
            ? (side == GmSide.Black ? human : 1 - human)
            : Random.Shared.Next(2);
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        _gameNumber++;
        _game = new GmGame();
        _startedAt = DateTime.UtcNow;
        CountMatch();
        _archived = false;
        _lastVersion = -1;
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { IsOver: true }; }
    }

    bool Do(string playerId, Func<GmGame, GmSide, bool> action)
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

    public bool Place(string playerId, int cell) => Do(playerId, (g, side) => g.Place(side, cell));

    public bool Resign(string playerId) => Do(playerId, (g, side) => g.Resign(side) && NoteResign(playerId));

    /// <summary>The move the computer (Difficult) would play for this player, or null if it isn't their turn. Asked again, the answer stays the same.</summary>
    public int? Hint(string playerId)
    {
        GmGame copy;
        int number, version;
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is not { IsOver: false } g || seat < 0 || g.ToMove != SideOfSeat(seat)) return null;
            (number, version) = (_gameNumber, g.Version);
            if (_hint is { } h && h.Game == number && h.Version == version) return h.Cell;
            copy = Replay(g);
        }
        int cell = GmBot.ChooseMove(copy, GmLevel.Difficult);
        lock (Sync) _hint = (number, version, cell);
        return cell;
    }

    /// <summary>A copy of the game to think about outside the lock.</summary>
    static GmGame Replay(GmGame g)
    {
        var copy = new GmGame();
        foreach (var cell in g.History) copy.Place(copy.ToMove, cell);
        return copy;
    }

    public bool Rematch(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { IsOver: true } || SeatOf(playerId) < 0) return false;
            _blackSeat = 1 - _blackSeat;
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
        var players = Enumerable.Range(0, 2).Select(seat => new FinishedPlayer(
            seat, (byte)SideOfSeat(seat), Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null)).ToList();
        // Result: 1 Black wins, 2 White wins, 3 draw. Side: 0 Black, 1 White.
        byte result = g.Winner switch { GmSide.Black => 1, GmSide.White => 2, _ => 3 };
        string details = JsonSerializer.Serialize(new { turnSeconds = Settings.TurnSeconds, botLevel = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(GameType.Gomoku, Code, _startedAt, DateTime.UtcNow,
            result, (byte)g.End, g.History.Count, g.MovesText(), details, players, BookMoves: []));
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
        bool changed = false;
        bool timedOut = !bot && Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds;
        if ((bot && elapsed >= BotMoveDelay) || timedOut)
        {
            // A computer seat plays at the room's level; a player who has left or run out of time gets a Medium move.
            var level = Seats[seat].IsBot ? Settings.BotLevel : GmLevel.Medium;
            changed = g.Place(g.ToMove, GmBot.ChooseMove(g, level));
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    public GmView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = SeatOf(playerId);
            var lobby = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new GmView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobby };

            GmSide? mySide = me >= 0 ? SideOfSeat(me) : null;
            bool myTurn = !g.IsOver && mySide == g.ToMove;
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
            if (g.Version != _lastVersion)
            {
                _lastVersion = g.Version;
                _moveStart = now;
            }
            double total = myTurn ? Settings.TurnSeconds : 0;
            double? left = total > 0 ? Math.Max(0, total - (now - _moveStart).TotalSeconds) : null;

            return new GmView
            {
                Code = Code,
                MySeat = me,
                MySide = mySide,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobby,
                Board = g.Board.ToArray(),
                ToMove = g.ToMove,
                MyTurn = myTurn,
                LastMove = g.LastMove,
                MoveCount = g.History.Count,
                IsOver = g.IsOver,
                Winner = g.Winner,
                End = g.End,
                WinningLine = g.WinningLine,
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
}
