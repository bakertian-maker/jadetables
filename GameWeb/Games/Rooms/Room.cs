using GameWeb.Games.Archive;
using GameWeb.Games.Health;

namespace GameWeb.Games.Rooms;

public sealed class Seat
{
    public string? PlayerId { get; set; }
    public string Name { get; set; } = "";
    public bool IsBot { get; set; }
    /// <summary>Which of the built-in bot personas sits here (index into Room.BotNames).</summary>
    public int BotIndex { get; set; } = -1;
    public int Connections { get; set; }
    public DateTime? DisconnectedAt { get; set; }
    public bool IsEmpty => PlayerId is null && !IsBot;
    public bool IsHuman => PlayerId is not null;
    public bool Connected => IsBot || Connections > 0;
}

public enum JoinOutcome { Seated, Rejoined, Spectating, Full }

/// <summary>
/// Shared room logic for every game: seats, host, connections, bots in empty seats, idle tracking.
/// Game-specific rooms derive from this and run their own rules on a server-side tick.
/// </summary>
public abstract class Room : IDisposable
{
    /// <summary>How long a disconnected player keeps their seat before a bot plays for them.</summary>
    public static readonly TimeSpan ReconnectGrace = TimeSpan.FromSeconds(60);

    /// <summary>Bot surnames; the UI shows them as "Bot Lin" or "电脑·林".</summary>
    public static readonly string[] BotNames = ["Lin", "Chan", "Wong", "Ho", "Lau", "Cheung"];

    readonly Timer _timer;
    protected readonly object Sync = new();

    protected Room(string code, int seatCount)
    {
        Code = code;
        Seats = Enumerable.Range(0, seatCount).Select(_ => new Seat()).ToArray();
        LastActivity = DateTime.UtcNow;
        _timer = new Timer(_ => SafeTick(), null, 200, 200);
    }

    public string Code { get; }
    public abstract string GameKey { get; }

    /// <summary>Where finished games are saved. Set by <see cref="RoomService"/>; does nothing in tests.</summary>
    public IGameArchive Archive { get; internal set; } = NullGameStore.Instance;

    /// <summary>Told how each game goes. Set by <see cref="RoomService"/>; null in most tests.</summary>
    internal GameWatch? Watch { get; set; }

    /// <summary>The opening book (Xiangqi). Set by <see cref="RoomService"/>; empty in tests.</summary>
    public IOpeningBook Book { get; internal set; } = NullGameStore.Instance;

    /// <summary>
    /// True while the site is about to update, when no new game or rematch may start.
    /// Set by <see cref="RoomService"/>; always false in tests.
    /// </summary>
    internal Func<bool> NewGamesClosed { get; set; } = () => false;

    /// <summary>The room's page, e.g. /mahjong/room/K7Q2M.</summary>
    public string Url => $"{GameKey}/room/{Code}";
    public Seat[] Seats { get; }
    public string? HostId { get; protected set; }
    public bool Started { get; protected set; }
    public DateTime LastActivity { get; protected set; }
    /// <summary>True once any player has taken a seat (rooms nobody joins are closed sooner).</summary>
    public bool EverJoined { get; private set; }

    /// <summary>Raised (outside the lock) whenever anything visible changes.</summary>
    public event Action? Changed;

    protected void NotifyChanged()
    {
        Interlocked.Exchange(ref _lastMove, DateTime.UtcNow.Ticks);
        _moved = true;
        NoteIfOver();
        NotifyView();
    }

    /// <summary>Something to show has changed, but the game hasn't moved on.</summary>
    protected void NotifyView()
    {
        Interlocked.Exchange(ref _lastChange, DateTime.UtcNow.Ticks);
        Changed?.Invoke();
    }

    long _lastChange = DateTime.UtcNow.Ticks;
    long _lastMove = DateTime.UtcNow.Ticks;

    /// <summary>
    /// True if somebody is in the middle of a game here. A game left open without a move for
    /// <see cref="UpdateMode.Abandoned"/> doesn't count.
    /// </summary>
    public bool IsBeingPlayed(DateTime now) =>
        Started && !IsFinished && HasConnectedHumans
        && now - new DateTime(Interlocked.Read(ref _lastChange), DateTimeKind.Utc) < UpdateMode.Abandoned;

    /// <summary>True if this player (by their browser identity) holds a seat here.</summary>
    public bool HasSeat(string playerId)
    {
        lock (Sync) return Seats.Any(s => s.PlayerId == playerId);
    }

    // ---- What Google Analytics may count (see GamePlay) ----

    /// <summary>Whether this is quick play against the computer, and the computer's level if the game has levels.</summary>
    protected abstract (bool QuickPlay, string? BotLevel) Setup { get; }

    /// <summary>The name this game is counted under.</summary>
    protected virtual string MeasuredAs => GameKey;

    /// <summary>True if this seat has lost while the others play on.</summary>
    protected virtual bool IsOut(int seat) => false;

    int _matches;
    readonly HashSet<string> _resigned = [];

    /// <summary>Each room calls this whenever it begins a new game. Call under the lock.</summary>
    protected void CountMatch()
    {
        EndPlayed(GameEnding.Restarted); // unless it was over, which has been noted by now
        _matches++;
        _resigned.Clear();
        var (quick, level) = Setup;
        int people = Seats.Count(s => s.IsHuman);
        _played = new PlayedGame
        {
            Game = MeasuredAs, RoomCode = Code, StartedAt = DateTime.UtcNow, People = (byte)people,
            Mode = ModeOf(quick, people), Level = Seats.Any(s => s.IsBot) ? level?.ToLowerInvariant() : null,
        };
        _waitingSince = null;
        Watch?.Note(_played);
        foreach (var seat in Seats)
            if (seat.PlayerId is { } id) Watch?.Player(id);
    }

    static string ModeOf(bool quick, int people) => quick ? "computer" : people > 1 ? "friends" : "room_alone";

    // ---- How games go, for the site's owner (see GameWatch) ----

    /// <summary>When the computer has to move and nothing happens for this long, something is wrong.</summary>
    internal static readonly TimeSpan StuckAfter = TimeSpan.FromSeconds(45);

    /// <summary>The game going on; null once its end has been noted.</summary>
    PlayedGame? _played;
    volatile bool _moved;
    bool _computerActs, _stuck;
    DateTime? _waitingSince;
    DateTime _lastTick;

    void EndPlayed(GameEnding ending, DateTime? at = null)
    {
        if (_played is not { } game) return;
        _played = null;
        _stuck = false;
        game.Ending = ending;
        game.EndedAt = at ?? DateTime.UtcNow;
        Watch?.Note(game);
    }

    void NoteIfOver()
    {
        lock (Sync)
            if (_played is not null && IsFinished) EndPlayed(_resigned.Count > 0 ? GameEnding.Resigned : GameEnding.Finished);
    }

    /// <summary>The room is being closed because everybody has gone.</summary>
    internal void NoteLeft()
    {
        NoteIfOver();
        lock (Sync)
        {
            if (_played is null) return;
            // The others may have played on after the last person resigned or was knocked out: over for everyone who was there.
            var people = Enumerable.Range(0, Seats.Length).Where(i => Seats[i].IsHuman).ToList();
            bool Resigned(int i) => _resigned.Contains(Seats[i].PlayerId!);
            EndPlayed(people.Count == 0 || !people.All(i => Resigned(i) || IsOut(i)) ? GameEnding.Left
                : people.Any(Resigned) ? GameEnding.Resigned : GameEnding.Finished,
                new DateTime(Interlocked.Read(ref _lastMove), DateTimeKind.Utc));
        }
    }

    /// <summary>Notes a problem in the game that is going on.</summary>
    protected void NoteFault(FaultKind kind, string message, Exception? exception = null)
    {
        lock (Sync)
            if (_played is not null) _played.Faults++;
        Watch?.Fault(kind, message, exception, MeasuredAs, Code);
    }

    /// <summary>To follow a computer move worked out in the background: notes it if that failed.</summary>
    protected void NoteIfFailed(Task work)
    {
        if (work.Exception?.InnerException is { } ex) NoteFault(FaultKind.Computer, $"{ex.GetType().Name}: {ex.Message}", ex);
    }

    /// <summary>A tick says that the computer, or the room itself, has to do something next.</summary>
    protected void ComputerActs() => _computerActs = true;

    /// <summary>Looks whether the computer has kept the players waiting for too long. Call under the lock after a tick.</summary>
    void WatchComputer(DateTime now, bool changed)
    {
        // Nobody was connected for a while, or the server slept: that time doesn't count.
        bool paused = now - _lastTick > TimeSpan.FromSeconds(5);
        _lastTick = now;
        if (changed || _moved || paused || !_computerActs || _played is null)
        {
            _moved = false;
            _stuck = false;
            _waitingSince = _computerActs ? now : null;
            return;
        }
        _waitingSince ??= now;
        if (_stuck || now - _waitingSince < StuckAfter) return;
        _stuck = true;
        NoteFault(FaultKind.Stuck, $"The computer had to move, but nothing happened for {StuckAfter.TotalSeconds:0} seconds.");
    }

    /// <summary>How the room stands now.</summary>
    internal LiveRoom Live()
    {
        lock (Sync)
        {
            var (quick, level) = Setup;
            int people = Seats.Count(s => s.IsHuman);
            return new LiveRoom(MeasuredAs, Code, Url, Started, ModeOf(quick, people), Seats.Any(s => s.IsBot) ? level?.ToLowerInvariant() : null,
                people, Seats.Count(s => s.IsHuman && s.Connections > 0), _played?.StartedAt ?? LastActivity,
                new DateTime(Interlocked.Read(ref _lastMove), DateTimeKind.Utc), _stuck, _played?.Faults ?? 0);
        }
    }

    /// <summary>Always true, to follow a resignation the game has accepted. Call under the lock.</summary>
    protected bool NoteResign(string playerId)
    {
        _resigned.Add(playerId);
        return true;
    }

    /// <summary>How this player's game stands; null for somebody without a seat.</summary>
    public GamePlay? PlayOf(string playerId)
    {
        lock (Sync)
        {
            int seat = Array.FindIndex(Seats, s => s.PlayerId is not null && s.PlayerId == playerId);
            if (seat < 0) return null;
            var (quick, level) = Setup;
            int people = Started ? Seats.Count(s => s.IsHuman) : 1; // the waiting room fills up: that is no news
            string? ending = !Started ? null : _resigned.Contains(playerId) ? "resigned" : IsFinished ? "finished" : IsOut(seat) ? "knocked_out" : null;
            return new GamePlay(
                MeasuredAs, $"{Code}-{Math.Max(1, _matches)}",
                Mode: ModeOf(quick, people),
                Difficulty: Seats.Any(s => s.IsBot) ? level?.ToLowerInvariant() : null,
                people, Private: !quick, Host: playerId == HostId, Started, Again: _matches > 1, Over: ending is not null, ending);
        }
    }

    /// <summary>True once the match has ended, so the room is no longer worth returning to.</summary>
    public virtual bool IsFinished => false;

    public bool HasConnectedHumans
    {
        get { lock (Sync) return Seats.Any(s => s.IsHuman && s.Connections > 0); }
    }

    /// <summary>True if a bot should act for this seat (a bot, or a player away past the grace period).</summary>
    protected bool IsBotControlled(int seat, DateTime now)
    {
        var s = Seats[seat];
        bool bot = s.IsBot || (s.Connections == 0 && s.DisconnectedAt is DateTime d && now - d > ReconnectGrace);
        if (bot) ComputerActs(); // rooms only ask about a seat that has something to do
        return bot;
    }

    protected bool IsAway(int seat) => Seats[seat] is { IsHuman: true, Connections: 0 };

    /// <summary>
    /// The one person playing here against the computer, for the site's owner to look over their shoulder
    /// (see <see cref="OwnerWatch"/>). Null before the start, when several people play, and for somebody who has a seat.
    /// </summary>
    internal (string PlayerId, string Name)? OnlyPersonFor(string viewerId)
    {
        lock (Sync)
        {
            if (!Started || Seats.Count(s => s.IsHuman) != 1) return null;
            var person = Seats.First(s => s.IsHuman);
            return person.PlayerId == viewerId ? null : (person.PlayerId!, person.Name);
        }
    }

    public JoinOutcome Connect(string playerId, string name)
    {
        JoinOutcome outcome;
        lock (Sync)
        {
            name = CleanName(name);
            int existing = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (existing >= 0)
            {
                var s = Seats[existing];
                // Nothing moved while nobody was here, so that time doesn't count against anyone.
                if (Started && !Seats.Any(x => x.IsHuman && x.Connections > 0))
                {
                    var now = Clock();
                    if (now > LastActivity) Paused(now - LastActivity);
                    LastActivity = now;
                }
                s.Connections++;
                s.DisconnectedAt = null;
                if (!Started) s.Name = name;
                outcome = JoinOutcome.Rejoined;
            }
            else if (!Started && Array.FindIndex(Seats, s => s.IsEmpty) is var free and >= 0)
            {
                Seats[free] = new Seat { PlayerId = playerId, Name = UniqueName(name), Connections = 1 };
                HostId ??= playerId;
                EverJoined = true;
                outcome = JoinOutcome.Seated;
                OnPlayerSeated(free);
            }
            else outcome = Started ? JoinOutcome.Spectating : JoinOutcome.Full;
        }
        NotifyView();
        return outcome;
    }

    public void Disconnect(string playerId)
    {
        lock (Sync)
        {
            int i = Array.FindIndex(Seats, s => s.PlayerId == playerId);
            if (i < 0) return;
            var s = Seats[i];
            s.Connections = Math.Max(0, s.Connections - 1);
            if (s.Connections == 0) s.DisconnectedAt = DateTime.UtcNow;
        }
        NotifyView();
    }

    public bool AddBot(string playerId)
    {
        lock (Sync)
        {
            if (Started || playerId != HostId) return false;
            int free = Array.FindIndex(Seats, s => s.IsEmpty);
            if (free < 0) return false;
            FillBot(free);
        }
        NotifyChanged();
        return true;
    }

    public bool RemoveSeat(string playerId, int seat)
    {
        lock (Sync)
        {
            if (Started || playerId != HostId || seat < 0 || seat >= Seats.Length) return false;
            if (Seats[seat].PlayerId == HostId) return false;
            Seats[seat] = new Seat();
        }
        NotifyChanged();
        return true;
    }

    protected void FillBot(int seat)
    {
        var used = Seats.Where(s => s.IsBot).Select(s => s.BotIndex).ToHashSet();
        int index = Enumerable.Range(0, BotNames.Length).First(i => !used.Contains(i));
        Seats[seat] = new Seat { IsBot = true, BotIndex = index, Name = "Bot " + BotNames[index] };
    }

    protected void FillEmptySeatsWithBots()
    {
        for (int i = 0; i < Seats.Length; i++)
            if (Seats[i].IsEmpty) FillBot(i);
    }

    /// <summary>Hands the host role to another seated player if the host has been gone too long.</summary>
    /// <summary>
    /// Frees waiting-room seats of players gone past the grace period, and hands the host role
    /// to another connected player if the host has gone. Returns true if anything changed.
    /// </summary>
    protected bool MaintainSeats(DateTime now)
    {
        bool changed = false;
        if (!Started)
        {
            for (int i = 0; i < Seats.Length; i++)
                if (Seats[i].IsHuman && Seats[i].Connections == 0 && Seats[i].DisconnectedAt is DateTime d && now - d > ReconnectGrace)
                {
                    Seats[i] = new Seat();
                    changed = true;
                }
        }
        var host = Seats.FirstOrDefault(s => s.PlayerId == HostId);
        bool hostGone = host is null || (host.Connections == 0 && host.DisconnectedAt is DateTime hd && now - hd > ReconnectGrace);
        if (hostGone && Seats.FirstOrDefault(s => s.IsHuman && s.Connections > 0) is { } next && next.PlayerId != HostId)
        {
            HostId = next.PlayerId;
            changed = true;
        }
        return changed;
    }

    string UniqueName(string name)
    {
        var used = Seats.Select(s => s.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
        if (!used.Contains(name)) return name;
        for (int n = 2; ; n++)
            if (!used.Contains($"{name} {n}")) return $"{name} {n}";
    }

    public static string CleanName(string? name)
    {
        name = (name ?? "").Trim();
        if (name.Length == 0) name = "Guest";
        return name.Length > 20 ? name[..20] : name;
    }

    protected virtual void OnPlayerSeated(int seat) { }

    /// <summary>The time source for game clocks. Tests replace it to move time forward.</summary>
    internal Func<DateTime> Clock { get; set; } = () => DateTime.UtcNow;

    /// <summary>Runs one timer tick now (tests).</summary>
    internal void TickNow() => SafeTick();

    void SafeTick()
    {
        bool changed;
        try
        {
            lock (Sync)
            {
                var now = Clock();
                if (!Seats.Any(s => s.IsHuman && s.Connections > 0)) return; // pause while nobody is here
                LastActivity = now;
                changed = MaintainSeats(now);
                _computerActs = false;
                bool moved = Tick(now);
                WatchComputer(now, moved);
                changed |= moved;
            }
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"Room {Code} tick failed: {ex}");
            NoteFault(FaultKind.Game, $"{ex.GetType().Name}: {ex.Message}", ex);
            return;
        }
        if (changed) NotifyChanged();
    }

    /// <summary>The room stood still this long, because nobody was here: move the game's clocks on by as much. Called under the room lock.</summary>
    protected virtual void Paused(TimeSpan pause) { }

    /// <summary>Called every 200 ms under the room lock. Return true if anything changed.</summary>
    protected abstract bool Tick(DateTime now);

    /// <summary>Starts the game (host only). Empty seats are filled with computer players.</summary>
    public abstract bool Start(string playerId);

    /// <summary>
    /// Copies of the seats for display. Player ids are replaced with a placeholder,
    /// because a player id is that player's secret.
    /// </summary>
    protected Seat[] SeatSnapshot() => Seats.Select(s => new Seat
    {
        Name = s.Name, IsBot = s.IsBot, BotIndex = s.BotIndex,
        PlayerId = s.PlayerId is null ? null : "x", Connections = s.Connections,
    }).ToArray();

    public void Dispose()
    {
        _timer.Dispose();
        GC.SuppressFinalize(this);
    }
}
