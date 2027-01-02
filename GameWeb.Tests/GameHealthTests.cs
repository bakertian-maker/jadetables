using GameWeb.Accounts;
using GameWeb.Data;
using GameWeb.Games.Gomoku;
using GameWeb.Games.Health;
using GameWeb.Games.Rooms;
using GameWeb.Games.ThreeKingdoms;
using GameWeb.Games.Xiangqi;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameWeb.Tests;

/// <summary>Every game in a room is noted with how it ended, and problems are noted with it.</summary>
public class GameHealthTests
{
    static List<T> Noted<T>(GameWatch watch)
    {
        var all = new List<T>();
        while (watch.Queue.TryRead(out var item)) if (item is T t) all.Add(t);
        return all;
    }

    static (RoomService Rooms, GameWatch Watch) Site()
    {
        var watch = new GameWatch();
        return (new RoomService(NullLogger<RoomService>.Instance, watch: watch), watch);
    }

    [Fact]
    public void AGameIsNoted_WhenItBegins_AndWhenItIsResigned_OnceEach()
    {
        var (rooms, watch) = Site();
        using var _ = rooms;
        var room = rooms.TryCreate(c => new GmRoom(c, new GmRoomSettings { QuickPlay = true, BotLevel = GmLevel.Difficult }))!;
        room.Connect("me", "Me");
        var begun = Assert.Single(Noted<PlayedGame>(watch));
        Assert.Equal(("gomoku", room.Code, "computer", "difficult", 1, GameEnding.Playing), (begun.Game, begun.RoomCode, begun.Mode, begun.Level, begun.People, begun.Ending));

        room.Resign("me");
        room.TickNow();
        var over = Assert.Single(Noted<PlayedGame>(watch));
        Assert.Equal((begun.Id, GameEnding.Resigned), (over.Id, over.Ending));
        Assert.NotNull(over.EndedAt);

        room.Rematch("me");
        Assert.NotEqual(begun.Id, Assert.Single(Noted<PlayedGame>(watch)).Id);
    }

    [Fact]
    public void EverybodyWhoBeginsAGame_IsCounted_ButNotTheComputer_NorByName()
    {
        var (rooms, watch) = Site();
        using var _ = rooms;
        var room = rooms.TryCreate(c => new TkRoom(c, new TkRoomSettings { Players = 4 }))!;
        room.Connect("a", "Ann");
        room.Connect("b", "Ben");
        Assert.Empty(Noted<PlayerHour>(watch)); // only waiting
        Assert.True(room.Start("a"));
        var noted = Noted<PlayerHour>(watch);
        Assert.Equal(["a", "b"], noted.Select(p => new[] { "a", "b" }.Single(id => SqlGameStore.PlayerKey(id).SequenceEqual(p.PlayerKey))).Order());
        Assert.All(noted, p => Assert.Equal((0, 0), (p.Hour.Minute, p.Hour.Second)));
    }

    [Fact]
    public void AGameEverybodyLeft_IsNotedWhenItsRoomCloses()
    {
        var (rooms, watch) = Site();
        using var _ = rooms;
        var room = rooms.TryCreate(c => new GmRoom(c, new GmRoomSettings { QuickPlay = true }))!;
        room.Connect("me", "Me");
        Assert.Single(rooms.Live());
        room.Disconnect("me");
        Assert.Single(rooms.Live());
        Assert.Empty(rooms.Live(DateTime.UtcNow.AddMinutes(11)));
        rooms.Cleanup(DateTime.UtcNow.AddMinutes(110));
        Assert.Single(rooms.RoomsWithSeatFor("me"));
        Assert.DoesNotContain(Noted<PlayedGame>(watch), g => g.Ending != GameEnding.Playing); // may still come back

        rooms.Cleanup(DateTime.UtcNow.AddMinutes(121));
        Assert.Equal(GameEnding.Left, Assert.Single(Noted<PlayedGame>(watch)).Ending);
        Assert.Empty(rooms.Live());
    }

    [Fact]
    public void ResigningWhileTheOthersPlayOn_IsNotLeaving()
    {
        var (rooms, watch) = Site();
        using var _ = rooms;
        var room = rooms.TryCreate(c => new TkRoom(c, new TkRoomSettings { QuickPlay = true, Players = 4 }))!;
        room.Connect("me", "Me");
        Assert.True(room.Resign("me"));
        room.Disconnect("me");
        rooms.Cleanup(DateTime.UtcNow.AddMinutes(121));
        Assert.Equal(GameEnding.Resigned, Noted<PlayedGame>(watch)[^1].Ending);
    }

    /// <summary>A room where the computer never moves, or the game fails.</summary>
    sealed class BrokenRoom(string code) : Room(code, 2)
    {
        public bool Fails, Moves;
        public override string GameKey => "gomoku";
        protected override (bool QuickPlay, string? BotLevel) Setup => (true, "Medium");
        public override bool Start(string playerId)
        {
            FillEmptySeatsWithBots();
            CountMatch();
            return Started = true;
        }
        protected override bool Tick(DateTime now)
        {
            if (Fails) throw new InvalidOperationException("No cards left for someone@example.com");
            return IsBotControlled(1, now) && Moves;
        }
    }

    [Fact]
    public void AComputerThatDoesNotMove_IsNotedOnce_AndShownUntilItMoves()
    {
        var watch = new GameWatch();
        using var room = new BrokenRoom("STUCK") { Watch = watch };
        var now = DateTime.UtcNow;
        room.Clock = () => Volatile.Read(ref now_[0]) is var t ? new DateTime(t, DateTimeKind.Utc) : now;
        void At(double seconds) { Volatile.Write(ref now_[0], now.AddSeconds(seconds).Ticks); room.TickNow(); }
        At(0);
        room.Connect("me", "Me");
        room.Start("me");
        for (int s = 1; s <= 40; s++) At(s);
        Assert.Empty(Noted<GameFault>(watch));
        for (int s = 41; s <= 60; s++) At(s);
        Assert.Equal((FaultKind.Stuck, "STUCK"), Assert.Single(Noted<GameFault>(watch)) is var f ? (f.Kind, f.RoomCode) : default);
        Assert.True(room.Live() is { ComputerStuck: true, Faults: 1 });

        room.Moves = true;
        At(61);
        Assert.False(room.Live().ComputerStuck);
    }

    readonly long[] now_ = [0];

    [Fact]
    public void TimeWithNobodyConnected_IsNotTheComputersFault()
    {
        var watch = new GameWatch();
        using var room = new BrokenRoom("PAUSE") { Watch = watch };
        var now = DateTime.UtcNow;
        Volatile.Write(ref now_[0], now.Ticks);
        room.Clock = () => new DateTime(Volatile.Read(ref now_[0]), DateTimeKind.Utc);
        room.Connect("me", "Me");
        room.Start("me");
        room.TickNow();
        room.Disconnect("me");
        Volatile.Write(ref now_[0], now.AddMinutes(5).Ticks);
        room.TickNow();
        room.Connect("me", "Me");
        room.TickNow();
        Assert.Empty(Noted<GameFault>(watch));
    }

    [Fact]
    public void AGameThatFailsAgainAndAgain_IsNotedOnce_WithoutEmailAddresses()
    {
        var watch = new GameWatch();
        using var room = new BrokenRoom("FAILS") { Watch = watch };
        room.Connect("me", "Me");
        room.Start("me");
        room.Fails = true;
        for (int i = 0; i < 20; i++) room.TickNow();
        var fault = Assert.Single(Noted<GameFault>(watch));
        Assert.Equal((FaultKind.Game, "gomoku", "InvalidOperationException: No cards left for (email)"), (fault.Kind, fault.Game, fault.Message));
        Assert.DoesNotContain("example.com", fault.Detail);
        Assert.Contains("BrokenRoom.Tick", fault.Detail);
        Assert.True(room.Live().Faults >= 20);
    }

    [Fact]
    public void ErrorsInTheLog_AreNoted_ButNotWarnings_NorTroubleWithTheDatabase()
    {
        var watch = new GameWatch();
        using var logs = new GameWatchLoggerProvider(watch);
        logs.CreateLogger("Microsoft.AspNetCore.Components.Server.Circuits.CircuitHost").LogError(new ArgumentException("Bad tile"), "Unhandled exception in circuit 'x1'.");
        logs.CreateLogger("Any").LogWarning("Careful");
        logs.CreateLogger("Microsoft.EntityFrameworkCore.Database.Command").LogError("No database");
        logs.CreateLogger(typeof(GameHealthStore).FullName!).LogCritical("No database");
        var fault = Assert.Single(Noted<GameFault>(watch));
        Assert.Equal((FaultKind.Page, "ArgumentException: Bad tile"), (fault.Kind, fault.Message));
    }

    [Theory]
    [InlineData("owner@example.com", true, "Owner@Example.com ", false, true)]
    [InlineData("owner@example.com", false, "owner@example.com", false, false)] // anybody could have typed it
    [InlineData("owner@example.com", false, "owner@example.com", true, true)]
    [InlineData("other@example.com", true, "owner@example.com", false, false)]
    [InlineData("owner@example.com", true, "", false, false)]
    [InlineData("owner@example.com", true, null, true, false)]
    public void OnlyTheOwnersConfirmedAccount_MaySeeThePage(string email, bool confirmed, string? owner, bool development, bool allowed) =>
        Assert.Equal(allowed, SiteOwner.Is(new ApplicationUser { Email = email, EmailConfirmed = confirmed }, owner, development));

    [Fact]
    public void WithoutAnAccount_NobodyIsTheOwner() => Assert.False(SiteOwner.Is(null, "owner@example.com", true));
}

/// <summary>Saving and adding up, in the developer's database; everything is rolled back.</summary>
[Collection(DatabaseCollection.Name)]
public class GameHealthStoreTests
{
    static GamesDbContext? Db()
    {
        var cs = new ConfigurationBuilder().AddUserSecrets(typeof(GamesDbContext).Assembly).AddEnvironmentVariables().Build().GetConnectionString("Games");
        if (string.IsNullOrWhiteSpace(cs)) return null;
        var db = new GamesDbContext(new DbContextOptionsBuilder<GamesDbContext>().UseSqlServer(cs).Options);
        db.Database.Migrate();
        return db;
    }

    [Fact]
    public async Task GamesAndProblems_AreSavedAndAddedUp()
    {
        await using var db = Db();
        if (db is null) return; // no database on this computer
        await using var transaction = await db.Database.BeginTransactionAsync();
        var start = new DateTime(2099, 1, 1, 12, 0, 0, DateTimeKind.Utc); // after every real game
        async Task Play(GameEnding ending, double minutes, string level = "easy", int faults = 0, bool begun = true)
        {
            var g = new PlayedGame { Game = "test", RoomCode = "TESTS", Mode = "computer", Level = level, People = 1, StartedAt = start };
            if (begun) await GameHealthStore.SaveAsync(db, g with { });
            if (ending == GameEnding.Playing) return;
            db.ChangeTracker.Clear();
            await GameHealthStore.SaveAsync(db, g with { Ending = ending, EndedAt = start.AddMinutes(minutes), Faults = faults });
            db.ChangeTracker.Clear();
        }
        await Play(GameEnding.Finished, 10);
        await Play(GameEnding.Finished, 20, "hard", faults: 2);
        await Play(GameEnding.Left, 1);
        await Play(GameEnding.Left, 5, begun: false); // its beginning couldn't be saved
        await Play(GameEnding.Playing, 0);

        var row = Assert.Single(await GameHealthStore.SummaryAsync(db, start, byLevel: false));
        Assert.Equal(new GameHealthRow("test", null, 2, 0, 2, 1, 0, 0, 1, 15, 3), row);
        Assert.Equal(0.5, row.FinishRate);
        Assert.Equal(["easy", "hard"], (await GameHealthStore.SummaryAsync(db, start, byLevel: true)).Select(r => r.Level));

        // The site starts again: the game still open was cut short, which isn't held against it.
        await GameHealthStore.CloseLeftOversAsync(db, start.AddHours(1));
        row = Assert.Single(await GameHealthStore.SummaryAsync(db, start, byLevel: false));
        Assert.Equal((1, 4), (row.SiteStopped, row.Counted));

        // Ann plays three times, twice in one hour; Ben played yesterday as well; Cat only last week and Dan last month.
        foreach (var (who, hours) in new[] { ("a", 0), ("a", 0), ("a", -23), ("b", -1), ("b", -24), ("c", -100), ("d", -600) })
        {
            await GameHealthStore.SaveAsync(db, new PlayerHour { Hour = start.AddHours(hours), PlayerKey = SqlGameStore.PlayerKey(who) });
            db.ChangeTracker.Clear();
        }
        Assert.Equal(new PlayerCounts(2, 1, 3, 4), await GameHealthStore.PlayersAsync(db, start.AddMinutes(40)));

        await GameHealthStore.SaveAsync(db, new GameFault { At = start, Kind = FaultKind.Stuck, Message = "test" });
        await GameHealthStore.CleanAsync(db, start.AddHours(1));
        Assert.False(await db.PlayedGames.AnyAsync(g => g.Game == "test"));
        Assert.False(await db.GameFaults.AnyAsync(f => f.At == start));
        Assert.False(await db.PlayerHours.AnyAsync(p => p.Hour == start));
    }
}
