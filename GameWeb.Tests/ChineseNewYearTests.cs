using GameWeb.Games.Catalog;
using GameWeb.Games.NewYear;
using GameWeb.Games.Rooms;
using GameWeb.Localization;
using GameWeb.Seo;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameWeb.Tests;

public class ChineseNewYearTests
{
    static DateTime Utc(int y, int m, int d, int h = 4) => new(y, m, d, h, 0, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(2024, 2, 10, 4)]    // Dragon
    [InlineData(2025, 1, 29, 5)]
    [InlineData(2026, 2, 17, 6)]
    [InlineData(2027, 2, 6, 7)]     // Goat
    [InlineData(2028, 1, 26, 8)]
    [InlineData(2029, 2, 13, 9)]
    [InlineData(2030, 2, 3, 10)]
    [InlineData(2031, 1, 23, 11)]
    [InlineData(2032, 2, 11, 0)]    // Rat
    [InlineData(2033, 1, 31, 1)]
    [InlineData(2034, 2, 19, 2)]    // after a leap eleventh month
    public void NewYearsDay_AndItsAnimal(int year, int month, int day, int animal)
    {
        Assert.Equal(new DateOnly(year, month, day), ChineseNewYear.FirstDayIn(year));
        Assert.Equal(animal, ChineseNewYear.At(Utc(year, 1, 2)).Animal);
    }

    [Fact]
    public void TheHomePageMentionsIt_FromFourWeeksBefore_ToTheLanternFestival()
    {
        Assert.False(ChineseNewYear.At(Utc(2027, 1, 8)).ShowOnHome);
        Assert.True(ChineseNewYear.At(Utc(2027, 1, 9)).ShowOnHome);
        Assert.True(ChineseNewYear.At(Utc(2027, 2, 6)).ShowOnHome);
        Assert.True(ChineseNewYear.At(Utc(2027, 2, 20)).ShowOnHome);
        Assert.False(ChineseNewYear.At(Utc(2027, 2, 21)).ShowOnHome);
        Assert.False(ChineseNewYear.At(Utc(2027, 7, 1)).ShowOnHome);
        Assert.False(ChineseNewYear.At(Utc(2027, 12, 28)).ShowOnHome);
        Assert.True(ChineseNewYear.At(Utc(2027, 12, 29)).ShowOnHome);   // New Year on 26 January 2028
    }

    [Fact]
    public void TheCountdown_RunsToTheDay_ThenCountsTheFestival()
    {
        var eve = ChineseNewYear.At(Utc(2027, 2, 5));
        Assert.Equal((1, 0, false), (eve.DaysToGo, eve.Day, eve.IsOn));
        Assert.Equal(eve.Today, eve.Eve);
        var first = ChineseNewYear.At(Utc(2027, 2, 6));
        Assert.Equal((0, 1, true), (first.DaysToGo, first.Day, first.IsOn));
        var last = ChineseNewYear.At(Utc(2027, 2, 20));
        Assert.Equal((0, 15, true), (last.DaysToGo, last.Day, last.IsOn));
        Assert.Equal(last.Today, last.LanternFestival);
        Assert.Equal(new DateOnly(2028, 1, 26), ChineseNewYear.At(Utc(2027, 2, 21)).FirstDay);
    }

    [Fact]
    public void TheDayChanges_AtMidnightInChina()
    {
        Assert.False(ChineseNewYear.At(Utc(2027, 2, 5, 15)).IsOn);
        Assert.True(ChineseNewYear.At(Utc(2027, 2, 5, 16)).IsOn);
    }

    [Fact]
    public void EveryFamilyGame_IsInTheCatalog_AndOpensItsOwnRoom()
    {
        var catalog = new GameCatalog();
        using var rooms = new RoomService(NullLogger<RoomService>.Instance);
        Assert.Equal(4, FamilyGames.People(FamilyGames.Suggested));
        Assert.Equal(0, FamilyGames.People("mahjong-solitaire"));
        foreach (var key in FamilyGames.Alone) Assert.NotNull(catalog.Find(key));
        foreach (var (people, games) in FamilyGames.Groups)
            foreach (var key in games)
            {
                Assert.NotNull(catalog.Find(key));
                var room = rooms.TryCreate(code => FamilyGames.Create(key, code))!;
                Assert.Equal(key, room.GameKey);
                Assert.Equal(JoinOutcome.Seated, room.Connect("host", "Ann"));
                for (int i = 1; i < people; i++) Assert.Equal(JoinOutcome.Seated, room.Connect($"p{i}", $"P{i}"));
                Assert.Equal(JoinOutcome.Full, room.Connect("late", "Late"));
                Assert.True(room.Start("host"));
            }
    }

    [Fact]
    public void ThePage_IsInTheSitemap() => Assert.Contains("/chinese-new-year", SearchFiles.Pages);

    [Fact]
    public void EverySharedLinkPicture_Exists_AndIsSmallEnoughForChatApps()
    {
        string www = Path.Combine(SourceFolder(), "..", "GameWeb", "wwwroot");
        foreach (var language in Enum.GetValues<Script>())
            foreach (bool newYear in new[] { false, true })
            {
                var file = new FileInfo(Path.Combine(www, GameWeb.Components.Shared.PageMeta.PictureFor(newYear, language)));
                Assert.True(file.Exists, file.FullName);
                Assert.InRange(file.Length, 1, 300 * 1024);
                var header = File.ReadAllBytes(file.FullName).AsSpan(16, 8);
                Assert.Equal(1200, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header));
                Assert.Equal(630, System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(header[4..]));
            }
        Assert.Equal(4, new[] { Script.Simplified, Script.Traditional }.Select(l => GameWeb.Components.Shared.PageMeta.PictureFor(true, l))
            .Append(GameWeb.Components.Shared.PageMeta.PictureFor(true, default)).Append("og-image.png").Distinct().Count());
    }

    static string SourceFolder([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;

    [Fact]
    public void RoomInvitationsHaveTheNewYearPicture_OnlyInSeason()
    {
        Assert.False(GameWeb.Components.Shared.PageMeta.InSeason(Utc(2027, 1, 8)));
        Assert.True(GameWeb.Components.Shared.PageMeta.InSeason(Utc(2027, 1, 9)));
        Assert.True(GameWeb.Components.Shared.PageMeta.InSeason(Utc(2027, 2, 20)));
        Assert.False(GameWeb.Components.Shared.PageMeta.InSeason(Utc(2027, 2, 21)));
    }
}
