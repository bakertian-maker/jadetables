using GameWeb.Games.BigTwo;
using GameWeb.Games.Checkers;
using GameWeb.Games.ChinesePoker;
using GameWeb.Games.DarkChess;
using GameWeb.Games.DouDizhu;
using GameWeb.Games.Go;
using GameWeb.Games.Gomoku;
using GameWeb.Games.Guandan;
using GameWeb.Games.Jungle;
using GameWeb.Games.Junqi;
using GameWeb.Games.Junqi4;
using GameWeb.Games.Mahjong;
using GameWeb.Games.Riichi;
using GameWeb.Games.Rooms;
using GameWeb.Games.RunFast;
using GameWeb.Games.ThreeKingdoms;
using GameWeb.Games.Sichuan;
using GameWeb.Games.Taiwanese;
using GameWeb.Games.TienLen;
using GameWeb.Games.Tractor;
using GameWeb.Games.Xiangqi;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameWeb.Tests;

public sealed class UpdateModeTests : IDisposable
{
    readonly string _file = Path.Combine(Path.GetTempPath(), $"update-{Guid.NewGuid():N}.json");
    readonly UpdateMode _update;
    readonly RoomService _rooms;

    public UpdateModeTests()
    {
        _update = new UpdateMode(_file, NullLogger.Instance);
        _rooms = new RoomService(NullLogger<RoomService>.Instance, update: _update);
    }

    public void Dispose()
    {
        _rooms.Dispose();
        _update.Dispose();
        File.Delete(_file);
    }

    static readonly DateTimeOffset Now = DateTimeOffset.UtcNow;

    void Announce(string token = "secret", int minutes = 20)
    {
        File.WriteAllText(_file, $$"""{ "token": "{{token}}", "until": "{{Now.AddMinutes(minutes):o}}" }""");
        _update.Check(Now);
    }

    static readonly Dictionary<string, Func<string, Room>> Games = new()
    {
        ["big-two"] = c => new BtRoom(c, new BtRoomSettings()),
        ["chinese-poker"] = c => new CpRoom(c, new CpRoomSettings()),
        ["checkers"] = c => new CcRoom(c, new CcRoomSettings()),
        ["dark-chess"] = c => new DcRoom(c, new DcRoomSettings()),
        ["doudizhu"] = c => new DdzRoom(c, new DdzRoomSettings()),
        ["go"] = c => new GoRoom(c, new GoRoomSettings()),
        ["gomoku"] = c => new GmRoom(c, new GmRoomSettings()),
        ["guandan"] = c => new GdRoom(c, new GdRoomSettings()),
        ["jungle"] = c => new JgRoom(c, new JgRoomSettings()),
        ["junqi"] = c => new JqRoom(c, new JqRoomSettings()),
        ["junqi-4"] = c => new J4Room(c, new J4RoomSettings()),
        ["mahjong"] = c => new MahjongRoom(c, new MjRoomSettings()),
        ["riichi-mahjong"] = c => new RcRoom(c, new RcRoomSettings()),
        ["run-fast"] = c => new RfRoom(c, new RfRoomSettings()),
        ["three-kingdoms"] = c => new TkRoom(c, new TkRoomSettings()),
        ["sichuan"] = c => new ScRoom(c, new ScRoomSettings()),
        ["taiwanese-mahjong"] = c => new TwRoom(c, new TwRoomSettings()),
        ["tien-len"] = c => new TlRoom(c, new TlRoomSettings()),
        ["tractor"] = c => new TrRoom(c, new TrRoomSettings()),
        ["xiangqi"] = c => new XiangqiRoom(c, new XqRoomSettings()),
    };

    public static TheoryData<string> AllGames => new(Games.Keys);

    [Fact]
    public void EveryRoomTypeIsTested() =>
        Assert.Equal(typeof(Room).Assembly.GetTypes().Count(t => t.IsSubclassOf(typeof(Room)) && !t.IsAbstract), Games.Count);

    [Theory, MemberData(nameof(AllGames))]
    public void NoNewGame_WhileAnUpdateIsPending_ButOpenOnesCarryOn(string game)
    {
        var playing = _rooms.TryCreate(Games[game])!;
        playing.Connect("p1", "One");
        Assert.True(playing.Start("p1"));
        var waiting = _rooms.TryCreate(Games[game])!;
        waiting.Connect("p2", "Two");

        Announce();
        Assert.Null(_rooms.TryCreate(Games[game]));
        Assert.Equal(UpdateMode.Refusal, _rooms.Refusal);
        Assert.False(waiting.Start("p2"));
        Assert.Equal(1, _rooms.GamesBeingPlayed(DateTime.UtcNow));

        File.Delete(_file);
        _update.Check(Now);
        Assert.True(waiting.Start("p2"));
        Assert.NotNull(_rooms.TryCreate(Games[game]));
    }

    [Fact]
    public void NoRematch_WhileAnUpdateIsPending()
    {
        var room = _rooms.TryCreate(c => new GmRoom(c, new GmRoomSettings()))!;
        room.Connect("p1", "One");
        room.Start("p1");
        Assert.True(room.Resign("p1"));
        Assert.Equal(0, _rooms.GamesBeingPlayed(DateTime.UtcNow)); // finished
        Announce();
        Assert.False(room.Rematch("p1"));
        File.Delete(_file);
        _update.Check(Now);
        Assert.True(room.Rematch("p1"));
    }

    [Fact]
    public void AbandonedAndEmptyGames_DontHoldUpAnUpdate()
    {
        var room = _rooms.TryCreate(c => new GmRoom(c, new GmRoomSettings { TurnSeconds = 0 }))!;
        room.Connect("p1", "One");
        room.Start("p1");
        Assert.Equal(1, _rooms.GamesBeingPlayed(DateTime.UtcNow));
        Assert.Equal(0, _rooms.GamesBeingPlayed(DateTime.UtcNow + UpdateMode.Abandoned + TimeSpan.FromSeconds(1)));
        room.Disconnect("p1");
        Assert.Equal(0, _rooms.GamesBeingPlayed(DateTime.UtcNow));
    }

    [Fact]
    public void SolitaireCounts_UntilItIsOver()
    {
        var board = new object();
        _update.SoloMove(board);
        Assert.Equal(1, _rooms.GamesBeingPlayed(DateTime.UtcNow));
        Assert.Equal(0, _rooms.GamesBeingPlayed(DateTime.UtcNow + UpdateMode.Abandoned + TimeSpan.FromSeconds(1)));
        _update.SoloOver(board);
        Assert.Equal(0, _rooms.GamesBeingPlayed(DateTime.UtcNow));
    }

    [Fact]
    public void OpensAgainByItself_WhenTheScriptNeverCameBack()
    {
        Announce(minutes: 20);
        Assert.True(_update.Pending);
        _update.Check(Now.AddMinutes(21));
        Assert.False(_update.Pending);
    }

    [Fact]
    public void HalfWrittenFile_ChangesNothing()
    {
        File.WriteAllText(_file, "{ \"tok");
        _update.Check(Now);
        Assert.False(_update.Pending);
        Announce();
        File.WriteAllText(_file, "{ \"tok");
        _update.Check(Now);
        Assert.True(_update.Pending);
        _update.Check(Now.AddMinutes(21));
        Assert.False(_update.Pending);
    }

    [Fact]
    public void OnlyTheScriptsToken_MayAskForTheCount()
    {
        Assert.False(_update.IsToken(null));
        Announce("secret");
        Assert.True(_update.IsToken("secret"));
        Assert.False(_update.IsToken("other"));
        Assert.False(_update.IsToken(null));
        Assert.False(_update.IsToken(""));
    }

    [Fact]
    public void TellsPagesOnce_WhenItChanges()
    {
        int changes = 0;
        _update.Changed += () => changes++;
        Announce();
        _update.Check(Now);
        Assert.Equal(1, changes);
        File.Delete(_file);
        _update.Check(Now);
        Assert.Equal(2, changes);
    }
}
