using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Junqi;

public sealed class JqRoomSettings
{
    /// <summary>Seconds per move; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    /// <summary>Fill the other seat with the computer and start as soon as the creator arrives.</summary>
    public bool QuickPlay { get; set; }
    /// <summary>How well the computer plays, if it takes a seat.</summary>
    public JqLevel BotLevel { get; set; } = JqLevel.Medium;

    /// <summary>Time to arrange pieces before the room marks you ready.</summary>
    public int SetupSeconds => TurnSeconds == 0 ? 0 : 120;
}

/// <summary>A piece as one viewer may see it: Type is null for an opponent's hidden piece.</summary>
public sealed record JqPieceView(int Id, JqSide Side, JqType? Type);

/// <summary>A past move as one viewer may see it: each type is shown only if it was the viewer's piece (or the game is over).</summary>
public sealed record JqLogView(JqSide Side, int From, int To, JqOutcome Outcome, JqType? Attacker, JqType? Defender);

public sealed class JqView
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public JqSide? MySide { get; init; }
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required JqRoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public JqPhase Phase { get; init; }
    public JqSide ToMove { get; init; }
    public bool MyTurn { get; init; }
    public IReadOnlyList<JqPieceView?> Board { get; init; } = [];
    /// <summary>Where each of my pieces may move (only on my turn).</summary>
    public IReadOnlyDictionary<int, List<int>> Moves { get; init; } = new Dictionary<int, List<int>>();
    public bool[] Ready { get; init; } = new bool[2];
    public bool[] FlagShown { get; init; } = new bool[2];
    /// <summary>Seat names by side (Red, Blue).</summary>
    public string[] Names { get; init; } = ["", ""];
    public bool[] IsBot { get; init; } = new bool[2];
    public int[] BotIndex { get; init; } = [-1, -1];
    public bool[] Away { get; init; } = new bool[2];
    public IReadOnlyList<JqLogView> Log { get; init; } = [];
    /// <summary>My lost pieces (types); the opponent's are counted only, unless the game is over.</summary>
    public IReadOnlyList<JqType> MyLosses { get; init; } = [];
    public int TheirLossCount { get; init; }
    public JqSide? Winner { get; init; }
    public JqEnd End { get; init; }
    public int MovesSinceBattle { get; init; }
    public int Version { get; init; }
    /// <summary>Counts the games in this room, so that a rematch isn't taken for more of the same game.</summary>
    public int GameNumber { get; init; }
    public int MoveCount { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }
}

public sealed class JqRoom : Room
{
    static readonly TimeSpan BotMoveDelay = TimeSpan.FromMilliseconds(900);
    static readonly TimeSpan BotSetupDelay = TimeSpan.FromMilliseconds(1500);

    JqGame? _game;
    int _gameNumber;
    (int Game, int Version, JqMove? Move)? _hint;
    int _redSeat;
    int _lastVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _startedAt;
    bool _archived;

    public JqRoom(string code, JqRoomSettings settings) : base(code, 2)
    {
        Settings = settings;
    }

    public override string GameKey => "junqi";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public JqRoomSettings Settings { get; }

    JqSide SideOfSeat(int seat) => seat == _redSeat ? JqSide.Red : JqSide.Blue;
    int SeatOfSide(JqSide side) => side == JqSide.Red ? _redSeat : 1 - _redSeat;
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
        _redSeat = Random.Shared.Next(2);
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        _gameNumber++;
        _game = new JqGame();
        _startedAt = DateTime.UtcNow;
        CountMatch();
        _archived = false;
        _lastVersion = -1;
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { IsOver: true }; }
    }

    // ---------- Player actions ----------

    bool Do(string playerId, Func<JqGame, JqSide, bool> action)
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

    public bool Swap(string playerId, int a, int b) => Do(playerId, (g, side) => g.Swap(side, a, b));

    public bool Shuffle(string playerId) => Do(playerId, (g, side) => g.Arrange(side, JqLayouts.Random(side, Random.Shared)));

    public bool SetReady(string playerId) => Do(playerId, (g, side) => g.SetReady(side));

    public bool Move(string playerId, JqMove move) => Do(playerId, (g, side) => g.Move(side, move));

    public bool Resign(string playerId) => Do(playerId, (g, side) => g.Resign(side) && NoteResign(playerId));

    /// <summary>The move the Difficult computer would play for this player, or null if it isn't their turn. Asked again, the answer stays the same.</summary>
    public JqMove? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is not { Phase: JqPhase.Play } g || seat < 0 || g.ToMove != SideOfSeat(seat)) return null;
            if (_hint is not { } h || h.Game != _gameNumber || h.Version != g.Version)
                _hint = h = (_gameNumber, g.Version, JqBot.ChooseMove(g, g.ToMove, JqLevel.Difficult));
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
        var players = Enumerable.Range(0, 2).Select(seat =>
        {
            var side = SideOfSeat(seat);
            return new FinishedPlayer(seat, (byte)side, Seats[seat].PlayerId, Seats[seat].IsBot,
                Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null);
        }).ToList();
        byte result = g.Winner switch { JqSide.Red => 1, JqSide.Blue => 2, _ => 3 };
        string details = JsonSerializer.Serialize(new { turnSeconds = Settings.TurnSeconds, botLevel = Settings.BotLevel.ToString() });
        Archive.Save(new FinishedGame(GameType.Junqi, Code, _startedAt, DateTime.UtcNow,
            result, (byte)g.End, g.History.Count, g.MovesText(), details, players, BookMoves: []));
    }

    protected override void Paused(TimeSpan pause) => _phaseStart += pause;

    // ---------- Timer ----------

    protected override bool Tick(DateTime now)
    {
        var g = _game;
        if (g is null || g.IsOver) return false;
        if (g.Version != _lastVersion)
        {
            _lastVersion = g.Version;
            _phaseStart = now;
        }
        var elapsed = now - _phaseStart;
        bool changed = false;

        if (g.Phase == JqPhase.Setup)
        {
            for (int seat = 0; seat < 2 && g.Phase == JqPhase.Setup; seat++)
            {
                var side = SideOfSeat(seat);
                if (g.Ready[(int)side]) continue;
                bool auto = IsBotControlled(seat, now) ? elapsed >= BotSetupDelay
                    : Settings.SetupSeconds > 0 && elapsed.TotalSeconds >= Settings.SetupSeconds;
                if (auto) changed |= g.SetReady(side);
            }
        }
        else if (g.Phase == JqPhase.Play)
        {
            int seat = SeatOfSide(g.ToMove);
            bool bot = IsBotControlled(seat, now);
            bool timedOut = Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds;
            if ((bot && elapsed >= BotMoveDelay) || (!bot && timedOut))
            {
                // A computer seat plays at the room's level; a player who ran out of time gets a Medium move.
                var level = Seats[seat].IsBot ? Settings.BotLevel : JqLevel.Medium;
                if (JqBot.ChooseMove(g, g.ToMove, level) is { } m) changed = g.Move(g.ToMove, m);
            }
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    // ---------- View ----------

    public JqView GetView(string playerId)
    {
        lock (Sync)
        {
            int me = SeatOf(playerId);
            var lobby = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new JqView { Code = Code, MySeat = me, IsHost = playerId == HostId, Started = false, Settings = Settings, LobbySeats = lobby };

            JqSide? mySide = me >= 0 ? SideOfSeat(me) : null;
            bool reveal = g.IsOver;
            bool Visible(JqPiece p) => reveal || p.Side == mySide || (p.Type == JqType.Flag && g.FlagShown[(int)p.Side]);

            var board = new JqPieceView?[JqBoard.Cells];
            for (int c = 0; c < JqBoard.Cells; c++)
                if (g.At(c) is { } p) board[c] = new JqPieceView(p.Id, p.Side, Visible(p) ? p.Type : null);

            var moves = new Dictionary<int, List<int>>();
            bool myTurn = g.Phase == JqPhase.Play && mySide == g.ToMove;
            if (myTurn)
                for (int c = 0; c < JqBoard.Cells; c++)
                    if (g.At(c) is { } p && p.Side == mySide && g.Destinations(c) is { Count: > 0 } d) moves[c] = d;

            var log = g.History.TakeLast(10).Select(h =>
            {
                var a = g.Piece(h.AttackerId);
                var d = h.DefenderId >= 0 ? g.Piece(h.DefenderId) : null;
                return new JqLogView(h.Side, h.From, h.To, h.Outcome,
                    reveal || a.Side == mySide ? a.Type : null,
                    d is not null && (reveal || d.Side == mySide) ? d.Type : null);
            }).ToList();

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

            if (g.Version != _lastVersion)
            {
                _lastVersion = g.Version;
                _phaseStart = DateTime.UtcNow;
            }
            double elapsed = (DateTime.UtcNow - _phaseStart).TotalSeconds;
            double total = 0;
            if (mySide is JqSide ms)
            {
                if (g.Phase == JqPhase.Setup && !g.Ready[(int)ms]) total = Settings.SetupSeconds;
                else if (myTurn) total = Settings.TurnSeconds;
            }
            double? left = total > 0 ? Math.Max(0, total - elapsed) : null;

            var theirs = mySide is JqSide side ? JqBoard.Other(side) : JqSide.Blue;
            return new JqView
            {
                Code = Code,
                MySeat = me,
                MySide = mySide,
                IsHost = playerId == HostId,
                Started = true,
                Settings = Settings,
                LobbySeats = lobby,
                Phase = g.Phase,
                ToMove = g.ToMove,
                MyTurn = myTurn,
                Board = board,
                Moves = moves,
                Ready = (bool[])g.Ready.Clone(),
                FlagShown = (bool[])g.FlagShown.Clone(),
                Names = names,
                IsBot = isBot,
                BotIndex = botIndex,
                Away = away,
                Log = log,
                MyLosses = mySide is JqSide own ? g.Lost(own).OrderByDescending(t => t).ToList() : [],
                TheirLossCount = g.Lost(theirs).Count(),
                Winner = g.Winner,
                End = g.End,
                MovesSinceBattle = g.MovesSinceBattle,
                Version = g.Version,
                GameNumber = _gameNumber,
                MoveCount = g.History.Count,
                SecondsLeft = left,
                SecondsTotal = total,
            };
        }
    }
}
