using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using System.Threading.Channels;

namespace GameWeb.Games.Health;

/// <summary>
/// Collects how games go and what goes wrong, for <see cref="Data.GameHealthStore"/> to save.
/// It only queues things, so it never slows a game down and never fails.
/// </summary>
public sealed partial class GameWatch
{
    /// <summary>The same problem in the same room is noted once in this time: a room that fails does so five times a second.</summary>
    public static readonly TimeSpan RepeatAfter = TimeSpan.FromMinutes(10);

    readonly Channel<object> _queue = Channel.CreateBounded<object>(
        new BoundedChannelOptions(2000) { FullMode = BoundedChannelFullMode.DropWrite, SingleReader = true });
    readonly ConcurrentDictionary<(FaultKind, string?, string), DateTime> _seen = new();

    /// <summary><see cref="PlayedGame"/> (begun or over), <see cref="PlayerHour"/> and <see cref="GameFault"/>, in order.</summary>
    internal ChannelReader<object> Queue => _queue.Reader;

    internal void Close() => _queue.Writer.TryComplete();

    /// <summary>A game has begun, or is over.</summary>
    public void Note(PlayedGame game) => _queue.Writer.TryWrite(game with { }); // a copy: the room goes on changing its own

    /// <summary>This player has begun a game.</summary>
    public void Player(string playerId) =>
        _queue.Writer.TryWrite(new PlayerHour { Hour = PlayerHour.HourOf(DateTime.UtcNow), PlayerKey = Data.SqlGameStore.PlayerKey(playerId) });

    public void Fault(FaultKind kind, string message, Exception? exception = null, string? game = null, string? roomCode = null)
    {
        var now = DateTime.UtcNow;
        message = Clean(message, GameFault.MessageLength)!;
        var key = (kind, roomCode, message);
        lock (_seen) // the same trouble can come from two threads at once
        {
            if (_seen.TryGetValue(key, out var last) && now - last < RepeatAfter) return;
            if (_seen.Count > 500)
                foreach (var old in _seen.Where(s => now - s.Value >= RepeatAfter || _seen.Count > 2000)) _seen.TryRemove(old.Key, out _);
            _seen[key] = now;
        }
        _queue.Writer.TryWrite(new GameFault
        {
            At = now, Kind = kind, Game = game, RoomCode = roomCode, Message = message,
            Detail = Clean(exception?.ToString(), GameFault.DetailLength),
        });
    }

    static string? Clean(string? text, int length)
    {
        if (text is null) return null;
        text = Email().Replace(text.Length > length * 2 ? text[..(length * 2)] : text, "(email)");
        return text.Length > length ? text[..length] : text;
    }

    [GeneratedRegex(@"[^\s<>""'(]+@[^\s<>""')]+")]
    private static partial Regex Email();
}

/// <summary>Passes every error the site logs on to <see cref="GameWatch"/>, such as a page that broke while somebody was playing.</summary>
public sealed class GameWatchLoggerProvider(GameWatch watch) : ILoggerProvider
{
    public ILogger CreateLogger(string category) => new Logger(watch, category);

    public void Dispose() { }

    sealed class Logger(GameWatch watch, string category) : ILogger
    {
        // Saving a problem can itself fail, when the database is away: noting that would go round in circles.
        readonly bool _on = !category.StartsWith("Microsoft.EntityFrameworkCore", StringComparison.Ordinal)
            && category != typeof(Data.GameHealthStore).FullName;
        readonly FaultKind _kind = category.Contains("Circuit", StringComparison.Ordinal) ? FaultKind.Page : FaultKind.Site;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel level) => _on && level is (LogLevel.Error or LogLevel.Critical);

        public void Log<TState>(LogLevel level, EventId id, TState state, Exception? exception, Func<TState, Exception?, string> text)
        {
            if (!IsEnabled(level)) return;
            // The log text of a broken page has a new number every time: the exception says more.
            watch.Fault(_kind, exception is null ? text(state, null) : $"{exception.GetType().Name}: {exception.Message}", exception);
        }
    }
}
