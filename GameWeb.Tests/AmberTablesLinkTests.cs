using GameWeb.Components.Shared;
using GameWeb.Localization;

namespace GameWeb.Tests;

/// <summary>Links to our other website, which has English and Simplified Chinese pages.</summary>
public class AmberTablesLinkTests
{
    [Theory]
    [InlineData("", Script.Latin, "https://www.ambertables.com/")]
    [InlineData("", Script.Simplified, "https://www.ambertables.com/zh-cn/")]
    [InlineData("chess", Script.Latin, "https://www.ambertables.com/chess")]
    [InlineData("chess", Script.Simplified, "https://www.ambertables.com/zh-cn/chess")]
    [InlineData("chess", Script.Traditional, "https://www.ambertables.com/zh-cn/chess")]
    public void Address_FollowsTheReadersLanguage(string game, Script language, string expected) =>
        Assert.Equal(expected, AmberTablesLink.Address(game, language));
}
