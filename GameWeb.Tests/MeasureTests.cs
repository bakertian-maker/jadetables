using System.Runtime.CompilerServices;
using GameWeb.Games.BigTwo;
using GameWeb.Games.Catalog;
using GameWeb.Games.Gomoku;
using GameWeb.Games.Mahjong;
using GameWeb.Games.Rooms;
using GameWeb.Games.ThreeKingdoms;
using GameWeb.Games.Xiangqi;
using GameWeb.Games.Xiangqi.Classics;

namespace GameWeb.Tests;

/// <summary>What the browser is told about a player's games, to count them in Google Analytics.</summary>
public class MeasureTests
{
    [Fact]
    public void QuickPlay_CountsFromStartToEnd_AndARematchIsANewGame()
    {
        using var room = new GmRoom("MEAS1", new GmRoomSettings { QuickPlay = true, BotLevel = GmLevel.Difficult });
        Assert.Null(room.PlayOf("me"));
        room.Connect("me", "Me");

        var play = room.PlayOf("me")!;
        Assert.Equal(new GamePlay("gomoku", "MEAS1-1", "computer", "difficult", 1, Private: false, Host: true, Started: true), play);

        Assert.True(room.Resign("me"));
        Assert.Equal(play with { Over = true, Ending = "resigned" }, room.PlayOf("me"));

        Assert.True(room.Rematch("me"));
        Assert.Equal(play with { Id = "MEAS1-2", Again = true }, room.PlayOf("me"));
    }

    [Fact]
    public void PrivateRoom_WithAFriend_EndsForBoth_ButOnlyOneResigned()
    {
        using var room = new XiangqiRoom("MEAS2", new XqRoomSettings());
        room.Connect("host", "Host");
        var waiting = room.PlayOf("host")!;
        room.Connect("friend", "Friend");
        Assert.Equal(waiting, room.PlayOf("host")); // somebody else sitting down is no news
        Assert.True(waiting is { Private: true, Host: true, Started: false, Over: false });
        Assert.False(room.PlayOf("friend")!.Host);

        room.Start("host");
        Assert.True(room.PlayOf("friend") is { Started: true, Mode: "friends", People: 2, Difficulty: null });
        Assert.Null(room.PlayOf("spectator"));

        room.Resign("friend");
        Assert.Equal("resigned", room.PlayOf("friend")!.Ending);
        Assert.Equal("finished", room.PlayOf("host")!.Ending);
    }

    [Fact]
    public void PrivateRoom_WithOnlyTheComputer_IsNotCountedAsFriends()
    {
        using var room = new BtRoom("MEAS3", new BtRoomSettings { BotLevel = BtLevel.Beginner });
        room.Connect("host", "Host");
        room.Start("host");
        Assert.True(room.PlayOf("host") is { Mode: "room_alone", Difficulty: "beginner", People: 1 });
    }

    [Fact]
    public void MahjongSaysItsLevel_AndClassicsAreCountedOnTheirOwn()
    {
        using var mahjong = new MahjongRoom("MEAS4", new MjRoomSettings { QuickPlay = true, BotLevel = MjLevel.Difficult });
        mahjong.Connect("me", "Me");
        Assert.True(mahjong.PlayOf("me") is { Game: "mahjong", Started: true, Difficulty: "difficult" });

        using var classic = new XiangqiRoom("MEAS5", new XqRoomSettings { QuickPlay = true, Classic = XqClassics.All[0].Key });
        classic.Connect("me", "Me");
        Assert.Equal("xiangqi-classics", classic.PlayOf("me")!.Game);
    }

    [Fact]
    public void ResigningWhileOthersPlayOn_EndsTheGameForThatPlayer()
    {
        using var room = new TkRoom("MEAS6", new TkRoomSettings { Players = 3 });
        room.Connect("host", "Host");
        room.Connect("friend", "Friend");
        room.Start("host");
        Assert.True(room.Resign("friend"));
        Assert.False(room.IsFinished);
        Assert.Equal("resigned", room.PlayOf("friend")!.Ending);
        Assert.False(room.PlayOf("host")!.Over);
    }

    [Fact]
    public void EveryRoomPage_ReportsItsGames()
    {
        var pages = Directory.GetFiles(Path.Combine(Repo(), "GameWeb", "Components", "Pages"), "*RoomPage.razor");
        // Three games have no rooms of their own: solitaire, and the two Xiangqi puzzle pages (classics use Xiangqi's).
        Assert.True(pages.Length >= new GameCatalog().Games.Count - 2);
        foreach (var page in pages)
            Assert.Contains("<GameMeasure Room=\"room\" PlayerId=\"@identity.Id\" />", File.ReadAllText(page));
    }

    static string Repo([CallerFilePath] string file = "") => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(file)!, ".."));
}
