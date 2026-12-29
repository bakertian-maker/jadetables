using GameWeb.Games.Mahjong;

namespace GameWeb.Tests;

/// <summary>The first-game tips at the mahjong tables.</summary>
public class MahjongGuideTests
{
    [Fact]
    public void UrgentTipsComeFirst_AndEachShowsOnce()
    {
        var g = new MjGuide(MjRules.HongKong);
        g.Load(null);
        MjTip[] now = [MjTip.Goal, MjTip.Discard, MjTip.Claim];
        foreach (var expected in new[] { MjTip.Claim, MjTip.Goal, MjTip.Discard })
        {
            Assert.Equal(expected, g.Next(now));
            g.MarkSeen(expected);
        }
        Assert.Null(g.Next(now));
        Assert.Null(g.Next([]));
    }

    [Fact]
    public void TheBrowserRemembers_AndEachGameHasItsOwnGoal()
    {
        var hk = new MjGuide(MjRules.HongKong);
        hk.MarkSeen(MjTip.Goal);
        hk.MarkSeen(MjTip.Discard);
        var again = new MjGuide(MjRules.HongKong);
        again.Load(hk.Saved);
        Assert.Null(again.Next([MjTip.Goal, MjTip.Discard]));
        var riichi = new MjGuide(MjRules.Riichi);
        riichi.Load(hk.Saved);
        Assert.Equal(MjTip.Goal, riichi.Next([MjTip.Goal, MjTip.Discard]));
        riichi.MarkSeen(MjTip.Goal);
        Assert.Null(riichi.Next([MjTip.Goal, MjTip.Discard]));   // discarding is the same everywhere
    }

    [Fact]
    public void SkippingTurnsThemAllOff_UntilAskedFor()
    {
        var g = new MjGuide(MjRules.Sichuan);
        g.MarkSeen(MjTip.Goal);
        g.TurnOff();
        var again = new MjGuide(MjRules.Taiwanese);
        again.Load(g.Saved);
        Assert.Null(again.Next(Enum.GetValues<MjTip>()));
        again.Restart();
        Assert.Equal(MjTip.Goal, again.Next([MjTip.Goal]));
        Assert.Equal("", again.Saved);
    }
}
