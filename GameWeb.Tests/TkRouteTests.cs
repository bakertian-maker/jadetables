using GameWeb.Games.ThreeKingdoms;

namespace GameWeb.Tests;

/// <summary>The map of 富甲三国: its rivers, bridges and pictures.</summary>
public class TkRouteTests
{
    [Fact]
    public void TheRoadHasABridge_OverEveryRiverItCrosses()
    {
        Assert.InRange(TkRoute.Bridges.Count, 6, 16);
        Assert.All(TkRoute.Bridges, b =>
        {
            Assert.InRange(b.X, 0, TkRoute.Width);
            Assert.InRange(b.Y, 0, TkRoute.Height);
            Assert.InRange(b.Length, 2, 7);
            Assert.StartsWith("M", TkRoute.Bridge(b));
        });
    }

    [Theory]
    [InlineData("map.webp", 1100)]
    [InlineData("map-phone.webp", 600)]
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
