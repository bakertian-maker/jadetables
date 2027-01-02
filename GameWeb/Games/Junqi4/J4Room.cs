using System.Text.Json;
using GameWeb.Games.Archive;
using GameWeb.Games.Junqi;
using GameWeb.Games.Rooms;

namespace GameWeb.Games.Junqi4;

public sealed class J4RoomSettings
{
    /// <summary>Seconds per move; 0 = no limit.</summary>
    public int TurnSeconds { get; set; } = 30;
    public bool QuickPlay { get; set; }
    public JqLevel BotLevel { get; set; } = JqLevel.Medium;
    public int SetupSeconds => TurnSeconds == 0 ? 0 : 150;
}

/// <summary>A piece as one viewer may see it: Type is null when it's hidden from them.</summary>
public sealed record J4PieceView(int Id, int Seat, JqType? Type);

/// <summary>A past move as one viewer may see it.</summary>
public sealed record J4LogView(int Seat, int From, int To, JqOutcome Outcome, JqType? Attacker, JqType? Defender, int DefenderSeat, int Eliminated);

public sealed class J4View
{
    public required string Code { get; init; }
    public int MySeat { get; init; } = -1;
    public bool IsHost { get; init; }
    public bool Started { get; init; }
    public required J4RoomSettings Settings { get; init; }
    public required IReadOnlyList<Seat> LobbySeats { get; init; }
    public J4Phase Phase { get; init; }
    public int ToMove { get; init; }
    public bool MyTurn { get; init; }
    public IReadOnlyList<J4PieceView?> Board { get; init; } = [];
    public IReadOnlyDictionary<int, List<int>> Moves { get; init; } = new Dictionary<int, List<int>>();
    public bool[] Ready { get; init; } = new bool[4];
    public bool[] Out { get; init; } = new bool[4];
    public bool[] FlagShown { get; init; } = new bool[4];
    public string[] Names { get; init; } = ["", "", "", ""];
    public bool[] IsBot { get; init; } = new bool[4];
    public int[] BotIndex { get; init; } = [-1, -1, -1, -1];
    public bool[] Away { get; init; } = new bool[4];
    public int[] PiecesLeft { get; init; } = new int[4];
    public IReadOnlyList<J4LogView> Log { get; init; } = [];
    public IReadOnlyList<JqType> MyLosses { get; init; } = [];
    public int? WinnerTeam { get; init; }
    public J4End End { get; init; }
    public int MovesSinceBattle { get; init; }
    public int Version { get; init; }
    /// <summary>Counts the games in this room, so that a rematch isn't taken for more of the same game.</summary>
    public int GameNumber { get; init; }
    public int MoveCount { get; init; }
    public double? SecondsLeft { get; init; }
    public double SecondsTotal { get; init; }
}

/// <summary>A four-seat Junqi room. Room seat i plays board seat i (0 South, 1 East, 2 North, 3 West); 0 + 2 against 1 + 3.</summary>
public sealed class J4Room : Room
{
    static readonly TimeSpan BotMoveDelay = TimeSpan.FromMilliseconds(800);
    static readonly TimeSpan BotSetupDelay = TimeSpan.FromMilliseconds(1500);

    J4Game? _game;
    int _gameNumber;
    (int Game, int Version, J4Move? Move)? _hint;
    int _lastVersion = -1;
    DateTime _phaseStart = DateTime.UtcNow;
    DateTime _startedAt;
    bool _archived;

    public J4Room(string code, J4RoomSettings settings) : base(code, 4)
    {
        Settings = settings;
    }

    public override string GameKey => "junqi-4";
    protected override (bool QuickPlay, string? BotLevel) Setup => (Settings.QuickPlay, Settings.BotLevel.ToString());
    public J4RoomSettings Settings { get; }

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
        NewGame();
        Started = true;
    }

    void NewGame()
    {
        _gameNumber++;
        _game = new J4Game();
        _startedAt = DateTime.UtcNow;
        CountMatch();
        _archived = false;
        _lastVersion = -1;
    }

    public override bool IsFinished
    {
        get { lock (Sync) return _game is { IsOver: true }; }
    }

    bool Do(string playerId, Func<J4Game, int, bool> action)
    {
        bool ok;
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is null || seat < 0) return false;
            ok = action(_game, seat);
            if (ok) ArchiveIfOver();
        }
        if (ok) NotifyChanged();
        return ok;
    }

    public bool Swap(string playerId, int a, int b) => Do(playerId, (g, s) => g.Swap(s, a, b));
    public bool Shuffle(string playerId) => Do(playerId, (g, s) => g.Arrange(s, J4Layouts.Random(s, Random.Shared)));
    public bool SetReady(string playerId) => Do(playerId, (g, s) => g.SetReady(s));
    public bool Move(string playerId, J4Move move) => Do(playerId, (g, s) => g.Move(s, move));
    public bool Resign(string playerId) => Do(playerId, (g, s) => g.Resign(s) && NoteResign(playerId));

    /// <summary>The move the Difficult computer would play for this player, or null if it isn't their turn. Asked again, the answer stays the same.</summary>
    public J4Move? Hint(string playerId)
    {
        lock (Sync)
        {
            int seat = SeatOf(playerId);
            if (_game is not { Phase: J4Phase.Play } g || seat < 0 || g.ToMove != seat) return null;
            if (_hint is not { } h || h.Game != _gameNumber || h.Version != g.Version)
                _hint = h = (_gameNumber, g.Version, J4Bot.ChooseMove(g, seat, JqLevel.Difficult));
            return h.Move;
        }
    }

    public bool Rematch(string playerId)
    {
        if (NewGamesClosed()) return false;
        lock (Sync)
        {
            if (_game is not { IsOver: true } || SeatOf(playerId) < 0) return false;
            NewGame();
        }
        NotifyChanged();
        return true;
    }

    void ArchiveIfOver()
    {
        if (_game is not { IsOver: true } g || _archived) return;
        _archived = true;
        var players = Enumerable.Range(0, 4).Select(seat => new FinishedPlayer(seat, (byte)J4Board.TeamOf(seat), Seats[seat].PlayerId, Seats[seat].IsBot,
            Seats[seat].IsBot ? (byte)Settings.BotLevel : null, null)).ToList();
        // Result: 1 team 0 (South + North) won, 2 team 1 won, 3 draw. Side: the team.
        byte result = g.WinnerTeam switch { 0 => 1, 1 => 2, _ => 3 };
        string details = JsonSerializer.Serialize(new { turnSeconds = Settings.TurnSeconds, botLevel = Settings.BotLevel.ToString(), outOrder = g.OutOrder });
        Archive.Save(new FinishedGame(GameType.Junqi4, Code, _startedAt, DateTime.UtcNow,
            result, (byte)g.End, g.History.Count, g.MovesText(), details, players, BookMoves: []));
    }

    protected override void Paused(TimeSpan pause) => _phaseStart += pause;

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
        if (g.Phase == J4Phase.Setup)
        {
            for (int seat = 0; seat < 4 && g.Phase == J4Phase.Setup; seat++)
            {
                if (g.Ready[seat]) continue;
                bool auto = IsBotControlled(seat, now) ? elapsed >= BotSetupDelay
                    : Settings.SetupSeconds > 0 && elapsed.TotalSeconds >= Settings.SetupSeconds;
                if (auto) changed |= g.SetReady(seat);
            }
        }
        else if (g.Phase == J4Phase.Play)
        {
            int seat = g.ToMove;
            bool bot = IsBotControlled(seat, now);
            bool timedOut = Settings.TurnSeconds > 0 && elapsed.TotalSeconds >= Settings.TurnSeconds;
            if ((bot && elapsed >= BotMoveDelay) || (!bot && timedOut))
            {
                var level = Seats[seat].IsBot ? Settings.BotLevel : JqLevel.Medium;
                if (J4Bot.ChooseMove(g, seat, level) is { } m) changed = g.Move(seat, m);
            }
        }
        if (changed) ArchiveIfOver();
        return changed;
    }

    public J4View GetView(string playerId)
    {
        lock (Sync)
        {
            int me = SeatOf(playerId);
            var lobby = SeatSnapshot();
            var g = _game;
            if (g is null)
                return new J4View { Code = Code, MySeat = me, IsHost = playerId == HostId, Settings = Settings, LobbySeats = lobby };

            bool reveal = g.IsOver;
            bool Visible(J4Piece p) => reveal || p.Seat == me || (p.Type == JqType.Flag && g.FlagShown[p.Seat]);
            var board = new J4PieceView?[J4Board.Cells];
            foreach (var c in J4Board.AllPosts)
                if (g.At(c) is { } p) board[c] = new J4PieceView(p.Id, p.Seat, Visible(p) ? p.Type : null);
            // After the game, lost pieces aren't on the board; still show every surviving one.

            var moves = new Dictionary<int, List<int>>();
            bool myTurn = g.Phase == J4Phase.Play && me >= 0 && g.ToMove == me;
            if (myTurn)
                foreach (var c in J4Board.AllPosts)
                    if (g.At(c) is { } p && p.Seat == me && g.Destinations(c) is { Count: > 0 } d) moves[c] = d;

            var log = g.History.TakeLast(12).Select(h =>
            {
                var a = g.Piece(h.AttackerId);
                var d = h.DefenderId >= 0 ? g.Piece(h.DefenderId) : null;
                return new J4LogView(h.Seat, h.From, h.To, h.Outcome,
                    reveal || a.Seat == me ? a.Type : null,
                    d is not null && (reveal || d.Seat == me) ? d.Type : null,
                    d?.Seat ?? -1, h.Eliminated);
            }).ToList();

            var now = DateTime.UtcNow;
            if (g.Version != _lastVersion) { _lastVersion = g.Version; _phaseStart = now; }
            double elapsed = (now - _phaseStart).TotalSeconds;
            double total = 0;
            if (me >= 0)
            {
                if (g.Phase == J4Phase.Setup && !g.Ready[me]) total = Settings.SetupSeconds;
                else if (myTurn) total = Settings.TurnSeconds;
            }
            double? left = total > 0 ? Math.Max(0, total - elapsed) : null;

            return new J4View
            {
                Code = Code,
                MySeat = me,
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
                Out = (bool[])g.Out.Clone(),
                FlagShown = (bool[])g.FlagShown.Clone(),
                Names = Seats.Select(s => s.Name).ToArray(),
                IsBot = Seats.Select(s => s.IsBot).ToArray(),
                BotIndex = Seats.Select(s => s.BotIndex).ToArray(),
                Away = Enumerable.Range(0, 4).Select(IsAway).ToArray(),
                PiecesLeft = Enumerable.Range(0, 4).Select(s => g.Pieces.Count(p => p.Seat == s && p.Alive)).ToArray(),
                Log = log,
                MyLosses = me >= 0 ? g.Lost(me).OrderByDescending(t => t).ToList() : [],
                WinnerTeam = g.WinnerTeam,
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
