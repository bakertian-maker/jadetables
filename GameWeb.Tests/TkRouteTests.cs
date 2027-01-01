using GameWeb.Games.ThreeKingdoms;

namespace GameWeb.Tests;

/// <summary>The map of 富甲三国: its roads and pictures.</summary>
public class TkRouteTests
{
    [Fact]
    public void RidersFollowTheRoad_FromEverySpaceToTheNext_AndAlongTheShortcuts()
    {
        int n = TkRoute.Points.Count;
        var rides = Enumerable.Range(0, n).SelectMany(i => new[] { (From: i, To: (i + 1) % n), (From: (i + 1) % n, To: i) })
            .Concat(TkBoard.Shortcuts.Select(s => (s.From, s.To)));
        foreach (var (from, to) in rides)
        {
            var way = TkRoute.Way(from, to).Split(' ').Select(v => double.Parse(v, System.Globalization.CultureInfo.InvariantCulture)).ToList();
            Assert.True(way.Count >= 8 && way.Count % 2 == 0);
            Assert.Equal(TkRoute.Points[from].X / 1.6, way[0], 0.01);
            Assert.Equal(TkRoute.Points[from].Y, way[1], 0.01);
            Assert.Equal(TkRoute.Points[to].X / 1.6, way[^2], 0.01);
            Assert.Equal(TkRoute.Points[to].Y, way[^1], 0.01);
        }
        Assert.Equal("", TkRoute.Way(0, 9));
        Assert.Equal("", TkRoute.Way(-1, 3));
    }

    [Fact]
    public void TheFirstRollWaitsUntilTheMapIsThere_ButNotForEver()
    {
        foreach (bool arrives in new[] { true, false })
        {
            using var room = new TkRoom("MAP1", new TkRoomSettings { QuickPlay = true, Players = 2, TurnSeconds = 10 }, new Random(3));
            var now = DateTime.UtcNow;
            room.Clock = () => now;
            room.Connect("me", "Me");
            room.MapLoading("somebody else");
            Assert.False(room.GetView("me").MapsLoading);
            room.MapLoading("me");
            for (int i = 0; i < 20; i++) { now = now.AddSeconds(1); room.TickNow(); }
            Assert.True(room.GetView("me").MapsLoading);
            Assert.Equal(0, room.Game!.RollNumber);
            if (arrives) room.MapLoaded("me");
            for (int i = 0; i < 20; i++) { now = now.AddSeconds(1); room.TickNow(); }
            Assert.False(room.GetView("me").MapsLoading);
            Assert.True(room.Game.RollNumber > 0);
            // Nobody can stop a game that is under way.
            room.MapLoading("me");
            Assert.False(room.GetView("me").MapsLoading);
        }
    }

    [Theory]
    [InlineData("map.webp", 2400)]
    [InlineData("map-phone.webp", 1000)]
    [InlineData("map-roads.webp", 1300)]
    [InlineData("map-roads-phone.webp", 650)]
    [InlineData("map-sea.webp", 60)]
    [InlineData("cloud-1.webp", 60)]
    [InlineData("cloud-2.webp", 60)]
    [InlineData("cloud-3.webp", 60)]
    public void ThePicturesOfTheMap_AreThere_AndNotTooLarge(string name, int mostKilobytes)
    {
        var file = new FileInfo(Path.Combine(Here(), "..", "GameWeb", "wwwroot", "img", "three-kingdoms", name));
        Assert.True(file.Exists, file.FullName);
        Assert.InRange(file.Length, 1000, mostKilobytes * 1024);
    }

    static string Here([System.Runtime.CompilerServices.CallerFilePath] string path = "") => Path.GetDirectoryName(path)!;
}
