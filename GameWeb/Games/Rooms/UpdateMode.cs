using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace GameWeb.Games.Rooms;

/// <summary>
/// "An update is coming": no new games start, players are told, and games in progress may finish.
/// Deploy/install-release.ps1 turns it on by writing <see cref="FileName"/> into the site folder and
/// waits until nobody is playing. The file says when to give up, so a script that was stopped halfway
/// can't keep the site closed.
/// </summary>
public sealed class UpdateMode : IDisposable
{
    public const string FileName = "update-pending.json";

    /// <summary>Shown when a new game can't start (translated by the page).</summary>
    public const string Refusal = "The site is about to update. Please start your game in a few minutes.";

    /// <summary>A game where nothing has happened for this long doesn't hold up an update.</summary>
    public static readonly TimeSpan Abandoned = TimeSpan.FromMinutes(5);

    sealed record Request(string? Token, DateTimeOffset Until);

    static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    readonly string _file;
    readonly ILogger _logger;
    readonly Timer? _timer;
    readonly ConcurrentDictionary<object, DateTime> _solo = new();
    volatile Request? _request;

    public UpdateMode(IHostEnvironment env, ILogger<UpdateMode> logger) : this(Path.Combine(env.ContentRootPath, FileName), logger) =>
        _timer = new Timer(_ => Check(DateTimeOffset.UtcNow), null, TimeSpan.Zero, TimeSpan.FromSeconds(2));

    internal UpdateMode(string file, ILogger logger) => (_file, _logger) = (file, logger);

    /// <summary>True while an update is waiting to be installed.</summary>
    public bool Pending => _request is not null;

    /// <summary>Raised when <see cref="Pending"/> changes.</summary>
    public event Action? Changed;

    /// <summary>Reads the file again.</summary>
    internal void Check(DateTimeOffset now)
    {
        Request? request;
        try
        {
            request = File.Exists(_file) ? JsonSerializer.Deserialize<Request>(File.ReadAllText(_file), Json) : null;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException)
        {
            // Probably still being written: look again next time, but never stay closed past the end.
            request = _request;
        }
        if (request is null || string.IsNullOrEmpty(request.Token) || request.Until <= now) request = null;

        bool was = Pending;
        _request = request;
        if (was == Pending) return;
        _logger.LogInformation("Update mode is {State}", Pending ? "on" : "off");
        Changed?.Invoke();
    }

    /// <summary>True if this is the token the install script wrote into the file.</summary>
    public bool IsToken(string? token) =>
        _request?.Token is { } expected && token is not null
        && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(token), Encoding.UTF8.GetBytes(expected));

    /// <summary>Notes a move in a game without a room (Mahjong Solitaire).</summary>
    public void SoloMove(object game) => _solo[game] = DateTime.UtcNow;

    /// <summary>The game without a room was finished, dealt again or left.</summary>
    public void SoloOver(object game) => _solo.TryRemove(game, out _);

    internal int ActiveSoloGames(DateTime now) => _solo.Values.Count(last => now - last < Abandoned);

    public void Dispose() => _timer?.Dispose();
}
