namespace GameWeb.Games.Health;

public enum GameEnding : byte
{
    /// <summary>Still going on.</summary>
    Playing = 0,
    Finished = 1,
    Resigned = 2,
    /// <summary>Everybody left and nobody came back before the room was closed.</summary>
    Left = 3,
    /// <summary>A new game was begun in the room before this one was over.</summary>
    Restarted = 4,
    /// <summary>The site stopped or was updated during the game.</summary>
    SiteStopped = 5,
}

/// <summary>
/// One game played in a room, whether or not it was finished, to find games that go wrong.
/// Says nothing about who played it.
/// </summary>
public sealed record PlayedGame
{
    public Guid Id { get; set; } = Guid.CreateVersion7();
    /// <summary>The game's key, such as "big-two".</summary>
    public string Game { get; set; } = "";
    public string RoomCode { get; set; } = "";
    /// <summary>"computer" (quick play), "friends" or "room_alone", as in <see cref="Rooms.GamePlay"/>.</summary>
    public string Mode { get; set; } = "";
    /// <summary>The computer's level; null if no computer plays.</summary>
    public string? Level { get; set; }
    public byte People { get; set; }
    public DateTime StartedAt { get; set; }
    /// <summary>When it was over, or for a game that was left, when something last happened in it.</summary>
    public DateTime? EndedAt { get; set; }
    public GameEnding Ending { get; set; }
    /// <summary>How many problems the room reported during the game.</summary>
    public int Faults { get; set; }
}

/// <summary>
/// Somebody began a game in this hour, to count how many different people play. Not tied to any game:
/// only the hour is kept, and the player as a one-way hash (see <see cref="Data.SqlGameStore.PlayerKey"/>).
/// </summary>
public sealed record PlayerHour
{
    /// <summary>The start of the hour, UTC.</summary>
    public DateTime Hour { get; set; }
    public byte[] PlayerKey { get; set; } = [];

    public static DateTime HourOf(DateTime t) => new(t.Year, t.Month, t.Day, t.Hour, 0, 0, t.Kind);
}

public enum FaultKind : byte
{
    /// <summary>A game's own code failed.</summary>
    Game = 1,
    /// <summary>The computer's move couldn't be worked out.</summary>
    Computer = 2,
    /// <summary>It was the computer's turn and nothing happened for a long time.</summary>
    Stuck = 3,
    /// <summary>A player's page broke ("Something went wrong").</summary>
    Page = 4,
    /// <summary>Anything else the site logged as an error.</summary>
    Site = 5,
}

/// <summary>A problem on the site. Email addresses are taken out of the texts.</summary>
public sealed record GameFault
{
    public const int MessageLength = 400, DetailLength = 4000;

    public long Id { get; set; }
    public DateTime At { get; set; }
    public FaultKind Kind { get; set; }
    public string? Game { get; set; }
    public string? RoomCode { get; set; }
    public string Message { get; set; } = "";
    /// <summary>Where in the code it happened.</summary>
    public string? Detail { get; set; }
}

/// <summary>A room as it stands now, for the site's owner.</summary>
public sealed record LiveRoom(
    string Game, string RoomCode, string Url, bool Started, string Mode, string? Level, int People, int PeopleHere,
    DateTime StartedAt, DateTime LastMove, bool ComputerStuck, int Faults);
