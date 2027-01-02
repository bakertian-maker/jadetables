using System.Collections.Concurrent;
using System.Security.Cryptography;
using GameWeb.Games.Archive;
using GameWeb.Games.Health;

namespace GameWeb.Games.Rooms;

/// <summary>In-memory registry of open rooms. Rooms with nobody connected are closed after a while.</summary>
public sealed class RoomService : IDisposable
{
    const string CodeChars = "ABCDEFGHJKMNPQRSTUVWXYZ23456789";
    /// <summary>Long enough to answer a call or have lunch and come back to the game. Nothing moves in a room while nobody is there.</summary>
    static readonly TimeSpan IdleTimeout = TimeSpan.FromHours(2);
    /// <summary>When the server is full, empty rooms make way after this.</summary>
    static readonly TimeSpan IdleTimeoutWhenFull = TimeSpan.FromMinutes(10);
    static readonly TimeSpan UnjoinedTimeout = TimeSpan.FromMinutes(2);

    /// <summary>Most rooms open at once; each runs its own timer, so this bounds server load.</summary>
    public const int MaxRooms = 500;

    readonly ConcurrentDictionary<string, Room> _rooms = new(StringComparer.OrdinalIgnoreCase);
    readonly Timer _cleanup;
    readonly ILogger<RoomService> _logger;
    readonly IGameArchive _archive;
    readonly IOpeningBook _book;
    readonly UpdateMode? _update;
    readonly GameWatch? _watch;

    public RoomService(ILogger<RoomService> logger, IGameArchive? archive = null, IOpeningBook? book = null, UpdateMode? update = null, GameWatch? watch = null)
    {
        _logger = logger;
        _archive = archive ?? NullGameStore.Instance;
        _book = book ?? NullGameStore.Instance;
        _update = update;
        _watch = watch;
        _cleanup = new Timer(_ => Cleanup(), null, TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(1));
    }

    public int Count => _rooms.Count;

    bool Closed => _update is { Pending: true };

    /// <summary>Why <see cref="TryCreate"/> made no room, for the lobby to show (translated by the page).</summary>
    public string Refusal => Closed ? UpdateMode.Refusal : "The server is busy right now. Please try again in a few minutes.";

    /// <summary>Games somebody is playing right now, in rooms and on their own. An update waits for these.</summary>
    public int GamesBeingPlayed(DateTime now) => _rooms.Values.Count(r => r.IsBeingPlayed(now)) + (_update?.ActiveSoloGames(now) ?? 0);

    /// <summary>
    /// Creates a room with a fresh code, or returns null when the server already has
    /// <see cref="MaxRooms"/> open or is about to update. <paramref name="create"/> builds the room for a given code.
    /// </summary>
    public T? TryCreate<T>(Func<string, T> create) where T : Room
    {
        if (Closed) return null;
        if (_rooms.Count >= MaxRooms) Cleanup(DateTime.UtcNow, IdleTimeoutWhenFull);
        if (_rooms.Count >= MaxRooms)
        {
            _logger.LogWarning("Room limit of {Max} reached", MaxRooms);
            return null;
        }
        while (true)
        {
            var code = RandomNumberGenerator.GetString(CodeChars, 5);
            var room = create(code);
            room.Archive = _archive;
            room.Book = _book;
            room.Watch = _watch;
            room.NewGamesClosed = () => Closed;
            if (_rooms.TryAdd(code, room))
            {
                _logger.LogInformation("Created {Game} room {Code}", room.GameKey, code);
                return room;
            }
            room.Dispose();
        }
    }

    public Room? Get(string code) => _rooms.TryGetValue(code.Trim(), out var r) ? r : null;

    /// <summary>Rooms with somebody in them, or a game left in the last ten minutes, the latest moves first (the site owner's page).</summary>
    public IReadOnlyList<LiveRoom> Live() => Live(DateTime.UtcNow);

    internal IReadOnlyList<LiveRoom> Live(DateTime now) =>
        _rooms.Values.Where(r => r.HasConnectedHumans || (r.Started && !r.IsFinished && now - r.LastActivity < TimeSpan.FromMinutes(10))).Select(r => r.Live()).OrderByDescending(r => r.LastMove).ToList();

    /// <summary>Unfinished rooms where this player holds a seat (optionally of one game), most recent first.</summary>
    public IReadOnlyList<Room> RoomsWithSeatFor(string playerId, string? gameKey = null) =>
        string.IsNullOrEmpty(playerId)
            ? []
            : _rooms.Values.Where(r => r.HasSeat(playerId) && !r.IsFinished && (gameKey is null || r.GameKey == gameKey))
                .OrderByDescending(r => r.LastActivity)
                .Take(3)
                .ToList();

    void Cleanup() => Cleanup(DateTime.UtcNow);

    internal void Cleanup(DateTime now, TimeSpan? idle = null)
    {
        foreach (var (code, room) in _rooms)
        {
            if (room.HasConnectedHumans) continue;
            var timeout = room.EverJoined ? idle ?? IdleTimeout : UnjoinedTimeout;
            if (now - room.LastActivity < timeout) continue;
            if (_rooms.TryRemove(code, out _))
            {
                room.Dispose();
                room.NoteLeft();
                _logger.LogInformation("Closed idle room {Code}", code);
            }
        }
    }

    public void Dispose()
    {
        _cleanup.Dispose();
        foreach (var r in _rooms.Values) r.Dispose();
    }
}
