using GameWeb.Games.Health;
using Microsoft.EntityFrameworkCore;

namespace GameWeb.Data;

/// <summary>How the games of one kind ended.</summary>
public sealed record GameHealthRow(string Game, string? Level, int Finished, int Resigned, int Left, int LeftEarly, int Restarted,
    int SiteStopped, int WithFaults, double? MinutesFinished, double? MinutesLeft)
{
    /// <summary>Games that reached an end of their own, or were given up; the site stopping is no fault of the game.</summary>
    public int Counted => Finished + Resigned + Left + Restarted;
    public double? FinishRate => Counted == 0 ? null : (double)Finished / Counted;
}

/// <summary>The same problem, as often as it was noted.</summary>
public sealed record FaultRow(FaultKind Kind, string? Game, string Message, int Times, DateTime Last, string? RoomCode, string? Detail);

/// <summary>How many different people began a game in the last 24 hours, the 24 hours before that, and longer.</summary>
public sealed record PlayerCounts(int Day, int DayBefore, int Week, int Month);

/// <summary>Saves and reads how games went. Kept for <see cref="Keep"/>.</summary>
public sealed class GameHealthStore(IDbContextFactory<GamesDbContext> factory, GameWatch watch, ILogger<GameHealthStore> logger) : BackgroundService
{
    public static readonly TimeSpan Keep = TimeSpan.FromDays(90);

    /// <summary>A game left within this time was hardly begun.</summary>
    public static readonly TimeSpan Early = TimeSpan.FromMinutes(2);

    readonly DateTime _siteStarted = DateTime.UtcNow;

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        await Task.Yield();
        await TryAsync(db => CloseLeftOversAsync(db, _siteStarted));
        var cleaned = DateTime.MinValue;
        await foreach (var item in watch.Queue.ReadAllAsync(CancellationToken.None)) // until Close, so nothing queued is lost
        {
            await TryAsync(db => SaveAsync(db, item));
            if (DateTime.UtcNow - cleaned < TimeSpan.FromDays(1)) continue;
            cleaned = DateTime.UtcNow;
            await TryAsync(db => CleanAsync(db, cleaned - Keep));
        }
    }

    public override Task StopAsync(CancellationToken cancellationToken)
    {
        watch.Close();
        return base.StopAsync(cancellationToken);
    }

    async Task TryAsync(Func<GamesDbContext, Task> work)
    {
        try
        {
            await using var db = await factory.CreateDbContextAsync();
            await work(db);
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Could not save how a game went");
        }
    }

    /// <summary>Games still open from before the site started were cut short by it.</summary>
    internal static Task<int> CloseLeftOversAsync(GamesDbContext db, DateTime siteStarted) =>
        db.PlayedGames.Where(g => g.Ending == GameEnding.Playing && g.StartedAt < siteStarted)
            .ExecuteUpdateAsync(s => s.SetProperty(g => g.Ending, GameEnding.SiteStopped));

    internal static async Task CleanAsync(GamesDbContext db, DateTime before)
    {
        await db.PlayedGames.Where(g => g.StartedAt < before).ExecuteDeleteAsync();
        await db.GameFaults.Where(f => f.At < before).ExecuteDeleteAsync();
        await db.PlayerHours.Where(p => p.Hour < before).ExecuteDeleteAsync();
    }

    internal static async Task SaveAsync(GamesDbContext db, object item)
    {
        if (item is GameFault fault) db.GameFaults.Add(fault);
        else if (item is PlayerHour player)
        {
            if (await db.PlayerHours.AnyAsync(p => p.Hour == player.Hour && p.PlayerKey == player.PlayerKey)) return;
            db.PlayerHours.Add(player);
        }
        else if (item is PlayedGame game)
        {
            if (game.Ending != GameEnding.Playing && await db.PlayedGames.Where(g => g.Id == game.Id).ExecuteUpdateAsync(s => s
                    .SetProperty(g => g.Ending, game.Ending).SetProperty(g => g.EndedAt, game.EndedAt).SetProperty(g => g.Faults, game.Faults)) > 0)
                return;
            db.PlayedGames.Add(game); // begun, or its beginning couldn't be saved
        }
        await db.SaveChangesAsync();
    }

    public async Task<PlayerCounts> PlayersAsync(DateTime now, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await PlayersAsync(db, now, ct);
    }

    internal static async Task<PlayerCounts> PlayersAsync(GamesDbContext db, DateTime now, CancellationToken ct = default)
    {
        // Whole hours are kept, so a day is this hour and the 23 before it.
        var end = PlayerHour.HourOf(now).AddHours(1);
        Task<int> Count(DateTime from, DateTime to) =>
            db.PlayerHours.Where(p => p.Hour >= from && p.Hour < to).Select(p => p.PlayerKey).Distinct().CountAsync(ct);
        return new PlayerCounts(await Count(end.AddDays(-1), end), await Count(end.AddDays(-2), end.AddDays(-1)),
            await Count(end.AddDays(-7), end), await Count(end.AddDays(-30), end));
    }

    public async Task<IReadOnlyList<GameHealthRow>> SummaryAsync(DateTime since, bool byLevel, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await SummaryAsync(db, since, byLevel, ct);
    }

    internal static async Task<IReadOnlyList<GameHealthRow>> SummaryAsync(GamesDbContext db, DateTime since, bool byLevel, CancellationToken ct = default)
    {
        int early = (int)Early.TotalSeconds;
        var groups = await db.PlayedGames.AsNoTracking()
            .Where(g => g.StartedAt >= since && g.Ending != GameEnding.Playing)
            .Select(g => new
            {
                g.Game, Level = byLevel ? g.Level : null, g.Ending, g.Faults,
                Seconds = g.EndedAt == null ? 0 : EF.Functions.DateDiffSecond(g.StartedAt, g.EndedAt.Value),
            })
            .GroupBy(g => new { g.Game, g.Level, g.Ending })
            .Select(g => new
            {
                g.Key.Game, g.Key.Level, g.Key.Ending, Count = g.Count(), Seconds = g.Sum(x => (long)x.Seconds),
                Early = g.Sum(x => x.Seconds < early ? 1 : 0), Faulty = g.Sum(x => x.Faults > 0 ? 1 : 0),
            })
            .ToListAsync(ct);
        return groups.GroupBy(g => (g.Game, g.Level)).Select(row =>
        {
            int Count(GameEnding e) => row.Where(x => x.Ending == e).Sum(x => x.Count);
            double? Minutes(GameEnding e) => Count(e) == 0 ? null : row.Where(x => x.Ending == e).Sum(x => x.Seconds) / 60.0 / Count(e);
            return new GameHealthRow(row.Key.Game, row.Key.Level, Count(GameEnding.Finished), Count(GameEnding.Resigned), Count(GameEnding.Left),
                row.Where(x => x.Ending == GameEnding.Left).Sum(x => x.Early), Count(GameEnding.Restarted), Count(GameEnding.SiteStopped),
                row.Sum(x => x.Faulty), Minutes(GameEnding.Finished), Minutes(GameEnding.Left));
        }).OrderByDescending(r => r.Counted).ThenBy(r => r.Game).ThenBy(r => r.Level).ToList();
    }

    /// <summary>The latest games that weren't finished, or had a problem.</summary>
    public async Task<IReadOnlyList<PlayedGame>> UnfinishedAsync(DateTime since, int take, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        return await db.PlayedGames.AsNoTracking()
            .Where(g => g.StartedAt >= since && g.Ending != GameEnding.Playing && (g.Faults > 0 || (g.Ending != GameEnding.Finished && g.Ending != GameEnding.Resigned)))
            .OrderByDescending(g => g.StartedAt).Take(take).ToListAsync(ct);
    }

    public async Task<IReadOnlyList<FaultRow>> FaultsAsync(DateTime since, int take, CancellationToken ct = default)
    {
        await using var db = await factory.CreateDbContextAsync(ct);
        var latest = await db.GameFaults.AsNoTracking().Where(f => f.At >= since).OrderByDescending(f => f.At).Take(1000).ToListAsync(ct);
        return latest.GroupBy(f => (f.Kind, f.Game, f.Message))
            .Select(g => new FaultRow(g.Key.Kind, g.Key.Game, g.Key.Message, g.Count(), g.First().At, g.First().RoomCode, g.First().Detail))
            .Take(take).ToList();
    }
}
