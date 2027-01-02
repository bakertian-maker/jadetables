using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;
using GameWeb.Games.Xiangqi;

namespace GameWeb.Games.DarkChess;

public sealed class DcRoomSettings
{
    /// <summary>Seconds per move; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill the other seat with the computer and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>How well the computer plays, if it takes a seat.</summary>
    public DcLevel BotLevel { get; set; } = DcLevel.Medium;
    /// <summary>For a game against the computer: whether the player goes first (null: at random).</summary>
    public bool? PlayerFirst { get; set; }
}

public sealed class DcView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    /// <summary>0 if I went first, 1 if second, null if I'm watching.</summary>
    public int? MyPlayer { get; init; }
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required DcRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    /// <summary>What can be seen on each square: 0 empty, <see cref="DcRules.Hidden"/> face down, or the piece.</summary>
    public sbyte[] Board { get; init; } = [];
    /// <summary>My moves, by the square they start from (flips aren't listed). Only on my turn.</summary>
    public IReadOnlyDictionary<int, List<int>> Moves { get; init; } = new Dictionary<int, List<int>>();
    public int ToMove { get; init; }
    public bool MyTurn { get; init; }
    public DcMove? LastMove { get; init; }
    /// <summary>What the last move captured, or 0.</summary>
    public int LastCaptured { get; init; }
    public IReadOnlyList<int> Captured { get; init; } = [];
    public int FaceDown { get; init; }
    public int MoveCount { get; init; }
    /// <summary>Half-moves left before the game is drawn for lack of progress.</summary>
    public int MovesToDraw { get; init; }
    public bool IsOver { get; init; }
    public int? Winner { get; init; }
    public DcEnd End { get; init; }
    // By player: 0 went first, 1 second.
    public XqSide?[] Colours { get; init; } = new XqSide?[2];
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

/// <summary>A two-seat Dark Chess room. Who goes first is drawn at random and swaps on a rematch.</summary>
public sealed class DcRoom : Room
{
    static readonly TimeSpan BotMoveDelay = TimeSpan.FromMilliseconds(900);

    DcGame? _game;
    int _gameNumber;
    (int Game, int Version, DcMove Move)? _hint;
    int _firstSeat;
    int _lastVersion = -1;
    DateTime _moveStart = DateTime.UtcNow;
    DateTime _startedAt;
    bool _archived;

    public DcRoom(string code, DcRoomSettings settings) : base(code, 2)
    {
        Settings = settings;
    }

    public override string GameKey => "dark-chess";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public DcRoomSettings Settings { get; }

    int PlayerOfSeat(int seat) => seat == _firstSeat ? 0 : 1;
    int SeatOfPlayer(int player) => player == 0 ? _firstSeat : 1 - _firstSeat;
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
        _firstSeat = Settings.PlayerFirst is bool first && human >= 0 ? (first ? human : 1 - human) : Random.Shared.Next(2);
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        _gameNumber++;
        _game = new DcGame(Random.Shared);
        _startedAt = DateTime.UtcNow;
        CountMatch();
        _archived = false;
        _lastVersion = -1;
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { IsOver: true }; }
    }

    bool Do(string playerId, Func<DcGame, int, bool> action)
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

    public bool Play(string playerId, DcMove move) => Do(playerId, (g, player) => g.Play(player, move));

    public bool Resign(string playerId) => Do(playerId, (g, player) => g.Resign(player) && NoteResign(playerId));

    /// <summary>The move the Difficult computer would play for this player, or null if it isn't their turn. Asked again, the answer stays the same.</summary>
    public DcMove? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is not { IsOver: false } g || seat < 0 || g.ToMove != PlayerOfSeat(seat)) return null;
            if (_hint is not { } h || h.Game != _gameNumber || h.Version != g.Version)
                _hint = h = (_gameNumber, g.Version, DcBot.ChooseMove(g, DcLevel.Difficult));
            return h.Move;
        }
    }

    public bool Rematch(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { IsOver: true } || SeatOf(playerId) < 0) return false;
            _firstSeat = 1 - _firstSeat;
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
        // Side and result go by colour, as in Xiangqi. Side: 0 Red, 1 Black. Result: 1 Red wins, 2 Black wins, 3 draw.
        static byte Side(XqSide? colour) => colour == XqSide.Black ? (byte)1 : (byte)0;
        var players = Enumerable.Range(0, 2).Select(seat => new FinishedPlayer(
            seat, Side(g.ColourOf(PlayerOfSeat(seat))), Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null)).ToList();
        byte result = g.Winner is int winner ? (byte)(1 + Side(g.ColourOf(winner))) : (byte)3;
        string details = JsonSerializer.Serialize(new { turnSeconds = Settings.TurnSeconds, botLevel = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(GameType.DarkChess, Code, _startedAt, DateTime.UtcNow,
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
        if (!(bot && elapsed >= BotMoveDelay) && !timedOut) return false;
        // A computer seat plays at the room's level; a player who has left or run out of time gets a Medium move.
        var level = Seats[seat].IsBot ? Settings.BotLevel : DcLevel.Medium;
        bool changed = g.Play(g.ToMove, DcBot.ChooseMove(g, level));
        if (changed) ArchiveIfOver();
        return changed;
    }

    public DcView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = SeatOf(playerId);
            var lobby = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new DcView { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobby };

            int? myPlayer = me >= 0 ? PlayerOfSeat(me) : null;
            bool myTurn = !g.IsOver && myPlayer == g.ToMove;
            var names = new string[2];
            var isBot = new bool[2];
            var botIndex = new int[2];
            var away = new bool[2];
            for (int p = 0; p < 2; p++)
            {
                int seat = SeatOfPlayer(p);
                names[p] = Seats[seat].Name;
                isBot[p] = Seats[seat].IsBot;
                botIndex[p] = Seats[seat].BotIndex;
                away[p] = IsAway(seat);
            }

            var now = Clock();
            if (g.Version != _lastVersion)
            {
                _lastVersion = g.Version;
                _moveStart = now;
            }
            double total = myTurn ? Settings.TurnSeconds : 0;
            double? left = total > 0 ? Math.Max(0, total - (now - _moveStart).TotalSeconds) : null;

            return new DcView
            {
                Code = Code,
                MySeat = me,
                MyPlayer = myPlayer,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobby,
                Board = g.VisibleBoard(),
                Moves = myTurn
                    ? g.LegalMoves().Where(m => !m.IsFlip).GroupBy(m => m.From).ToDictionary(x => x.Key, x => x.Select(m => m.To).ToList())
                    : [],
                ToMove = g.ToMove,
                MyTurn = myTurn,
                LastMove = g.LastMove,
                LastCaptured = g is { LastMove: { IsFlip: false }, SinceProgress: 0 } ? g.Captured[^1] : 0,
                Captured = [.. g.Captured],
                FaceDown = g.FaceDownCount,
                MoveCount = g.MoveCount,
                MovesToDraw = DcGame.NoProgressLimit - g.SinceProgress,
                IsOver = g.IsOver,
                Winner = g.Winner,
                End = g.End,
                Colours = [g.ColourOf(0), g.ColourOf(1)],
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
