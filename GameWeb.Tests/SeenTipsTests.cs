using GameWeb.Games.Rooms;

namespace GameWeb.Tests;

/// <summary>The first-game tips at the Xiangqi, Big Two and Dou Dizhu tables.</summary>
public class SeenTipsTests
{
    static readonly GameTip Urgent = new("check", "a"), Goal = new("goal", "b"), Later = new("back", "c");

    [Fact]
    public void TipsComeInOrder_AndEachShowsOnce()
    {
        var s = new SeenTips();
        s.Load(null);
        GameTip[] now = [Urgent, Goal, Later];
        foreach (var expected in now)
        {
            Assert.Equal(expected, s.Next(now));
            s.MarkSeen(expected);
        }
        Assert.Null(s.Next(now));
        Assert.Null(s.Next([]));
    }

    [Fact]
    public void TheBrowserRemembers_WhateverTheLanguage()
    {
        var s = new SeenTips();
        s.MarkSeen(Goal);
        s.MarkSeen(Urgent);
        var again = new SeenTips();
        again.Load(s.Saved);
        Assert.Null(again.Next([Goal with { Text = "目标" }, Urgent]));
        Assert.Equal(Later, again.Next([Urgent, Goal, Later]));
    }

    [Fact]
    public void SkippingTurnsThemAllOff_UntilAskedFor()
    {
        var s = new SeenTips();
        s.MarkSeen(Goal);
        s.TurnOff();
        var again = new SeenTips();
        again.Load(s.Saved);
        Assert.Null(again.Next([Urgent, Goal, Later]));
        again.Restart();
        Assert.Equal(Goal, again.Next([Goal]));
        Assert.Equal("", again.Saved);
    }
}
