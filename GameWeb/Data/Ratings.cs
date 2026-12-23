using GameWeb.Games.Archive;
using GameWeb.Games.Checkers;
using GameWeb.Games.DarkChess;
using GameWeb.Games.Jungle;
using GameWeb.Games.Gomoku;
using GameWeb.Games.Junqi;
using GameWeb.Games.Xiangqi;
using Microsoft.EntityFrameworkCore;

namespace GameWeb.Data;

/// <summary>
/// Xiangqi, Junqi, Gomoku, Dark Chess, Jungle Chess and two-player Chinese Checkers ratings (Elo), one rating per game. After each saved game, every seat linked to an account is rated against its
/// opponent: the computer counts at a fixed rating for its level, another account at its current rating.
/// Games against a guest aren't rated (a guest has no rating to play against).
/// </summary>
public static class Ratings
{
    public const int Start = 1200;
    /// <summary>Games before a player appears on the leaderboard.</summary>
    public const int LeaderboardMinGames = 5;
    /// <summary>Faster movement while a rating is still finding its level.</summary>
    const int ProvisionalGames = 20;

    /// <summary>The computer's fixed rating at each level.</summary>
    public static int BotRating(XqLevel level) => level switch
    {
        XqLevel.Beginner => 800,
        XqLevel.Medium => 1200,
        _ => 1600,
    };

    /// <summary>
    /// The Junqi computer's fixed rating at each level, set from bot-against-bot games: Medium beats
    /// Beginner about 89% of the time and Difficult beats Medium about 82%.
    /// </summary>
    public static int BotRating(JqLevel level) => level switch
    {
        JqLevel.Beginner => 850,
        JqLevel.Medium => 1200,
        _ => 1450,
    };

    /// <summary>
    /// The Gomoku computer's fixed rating at each level, set from bot-against-bot games: Medium beats
    /// Beginner about 85% of the time and Difficult beats Medium about 90%.
    /// </summary>
    public static int BotRating(GmLevel level) => level switch
    {
        GmLevel.Beginner => 900,
        GmLevel.Medium => 1200,
        _ => 1580,
    };

    /// <summary>
    /// The Dark Chess computer's fixed rating at each level, set from bot-against-bot games: Medium scores
    /// about 92% against Beginner and Difficult about 73% against Medium (luck and draws keep it closer).
    /// </summary>
    public static int BotRating(DcLevel level) => level switch
    {
        DcLevel.Beginner => 780,
        DcLevel.Medium => 1200,
        _ => 1370,
    };

    /// <summary>
    /// The Jungle Chess computer's fixed rating at each level, set from bot-against-bot games: Medium scores
    /// about 87% against Beginner and Difficult about 82% against Medium.
    /// </summary>
    public static int BotRating(JgLevel level) => level switch
    {
        JgLevel.Beginner => 870,
        JgLevel.Medium => 1200,
        _ => 1460,
    };

    /// <summary>
    /// The Chinese Checkers computer's fixed rating at each level, for two-player games. With no luck in the
    /// game each level beats the one below almost every time (96% or more), so they are far apart.
    /// </summary>
    public static int BotRating(CcLevel level) => level switch
    {
        CcLevel.Beginner => 750,
        CcLevel.Medium => 1200,
        _ => 1750,
    };

    /// <summary>The games that have ratings. (Chinese Checkers only with two players.)</summary>
    public static bool IsRated(GameType type) => type is GameType.Xiangqi or GameType.Junqi or GameType.Gomoku or GameType.DarkChess or GameType.Jungle or GameType.Checkers;

    static int BotRating(GameType type, byte? level) => type switch
    {
        GameType.Junqi => BotRating((JqLevel)(level ?? (byte)JqLevel.Medium)),
        GameType.Gomoku => BotRating((GmLevel)(level ?? (byte)GmLevel.Medium)),
        GameType.DarkChess => BotRating((DcLevel)(level ?? (byte)DcLevel.Medium)),
        GameType.Jungle => BotRating((JgLevel)(level ?? (byte)JgLevel.Medium)),
        GameType.Checkers => BotRating((CcLevel)(level ?? (byte)CcLevel.Medium)),
        _ => BotRating((XqLevel)(level ?? (byte)XqLevel.Medium)),
    };

    /// <summary>The new rating after one game. <paramref name="score"/>: 1 win, 0.5 draw, 0 loss.</summary>
    public static int Update(int rating, int opponent, double score, int gamesPlayed)
    {
        double expected = 1 / (1 + Math.Pow(10, (opponent - rating) / 400.0));
        int k = gamesPlayed < ProvisionalGames ? 40 : 24;
        return (int)Math.Round(rating + k * (score - expected));
    }

    /// <summary>Rates a just-saved Xiangqi, Junqi, Gomoku, Dark Chess, Jungle Chess or two-player Chinese Checkers game for the accounts that played it. Call with the game's players.</summary>
    public static async Task ApplyAsync(GamesDbContext db, GameRecord game)
    {
        if (!IsRated(game.GameType) || game.Result is < 1 or > 3 || game.Players.Count != 2) return;

        var keys = game.Players.Where(p => p.PlayerKey is not null).Select(p => p.PlayerKey!).ToList();
        if (keys.Count == 0) return;
        var links = await db.PlayerLinks.Where(l => keys.Contains(l.PlayerKey)).ToListAsync();
        string? UserOf(GamePlayerRecord p) =>
            p.PlayerKey is null ? null : links.FirstOrDefault(l => l.PlayerKey.SequenceEqual(p.PlayerKey))?.UserId;

        var seats = game.Players.OrderBy(p => p.Seat).ToArray();
        var users = seats.Select(UserOf).ToArray();
        if (users[0] is not null && users[0] == users[1]) return;   // one account on both sides: not a real game

        var ratings = new PlayerRating?[2];
        for (int i = 0; i < 2; i++)
        {
            if (users[i] is not { } userId) continue;
            ratings[i] = await db.PlayerRatings.FindAsync(userId, game.GameType);
            if (ratings[i] is null)
            {
                ratings[i] = new PlayerRating { UserId = userId, GameType = game.GameType };
                db.PlayerRatings.Add(ratings[i]!);
            }
        }

        // Opponents' ratings as they were before this game.
        var before = ratings.Select(r => r?.Rating).ToArray();
        for (int i = 0; i < 2; i++)
        {
            if (ratings[i] is not { } mine) continue;
            var other = seats[1 - i];
            int? opponent = other.IsBot ? BotRating(game.GameType, other.BotLevel) : before[1 - i];
            if (opponent is null) continue;   // a guest

            // Result: 1 Red (Gomoku: Black) wins, 2 Black (Junqi: Blue; Gomoku: White) wins, 3 draw. Side: 0 first, 1 second.
            double score = game.Result == 3 ? 0.5 : (game.Result == 1) == (seats[i].Side == 0) ? 1 : 0;
            mine.Rating = Update(mine.Rating, opponent.Value, score, mine.Games);
            mine.Games++;
            if (score == 1) mine.Wins++;
            else if (score == 0) mine.Losses++;
            else mine.Draws++;
            mine.UpdatedAt = DateTime.UtcNow;
        }
        // A new player who only met a guest has nothing to record.
        foreach (var r in ratings)
            if (r is { Games: 0 } && db.Entry(r).State == EntityState.Added) db.Entry(r).State = EntityState.Detached;
        await db.SaveChangesAsync();
    }
}
