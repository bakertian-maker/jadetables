using GameWeb.Accounts;
using GameWeb.Games.BigTwo;
using GameWeb.Games.ChinesePoker;
using GameWeb.Games.DouDizhu;
using GameWeb.Games.Guandan;
using GameWeb.Games.Junqi;
using GameWeb.Games.Junqi4;
using GameWeb.Games.Mahjong;
using GameWeb.Games.Riichi;
using GameWeb.Games.Rooms;
using GameWeb.Games.RunFast;
using GameWeb.Games.Sichuan;
using GameWeb.Games.Taiwanese;
using GameWeb.Games.ThreeKingdoms;
using GameWeb.Games.TienLen;
using GameWeb.Games.Tractor;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

namespace GameWeb.Tests;

/// <summary>The site's owner may see the cards of somebody who plays alone against the computer; nobody else may, and never in a game between people.</summary>
public class OwnerWatchTests
{
    static OwnerWatch Watch() => new(new ServiceCollection().BuildServiceProvider(), NullLogger<OwnerWatch>.Instance);

    public static TheoryData<string> Games => new("big-two", "chinese-poker", "doudizhu", "guandan", "junqi", "junqi-4", "mahjong", "riichi",
        "run-fast", "sichuan", "taiwanese", "three-kingdoms", "tien-len", "tractor");

    static (Room Room, Func<string, int> SeatSeen) Open(string game)
    {
        switch (game)
        {
            case "big-two": { var r = new BtRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "chinese-poker": { var r = new CpRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "doudizhu": { var r = new DdzRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "guandan": { var r = new GdRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "junqi": { var r = new JqRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySide is null ? -1 : 0); }
            case "junqi-4": { var r = new J4Room("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "mahjong": { var r = new MahjongRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "riichi": { var r = new RcRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "run-fast": { var r = new RfRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "sichuan": { var r = new ScRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "taiwanese": { var r = new TwRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "three-kingdoms": { var r = new TkRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            case "tien-len": { var r = new TlRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
            default: { var r = new TrRoom("WATCH", new() { QuickPlay = true }); return (r, id => r.GetView(id).MySeat); }
        }
    }

    [Theory, MemberData(nameof(Games))]
    public void AnybodyElseWhoWatches_SeesNoHand_ButTheOnlyPersonsViewIsKnown(string game)
    {
        var (room, seatSeen) = Open(game);
        using var _ = room;
        Assert.Null(room.OnlyPersonFor("owner"));                       // nobody there yet
        room.Connect("ann", "Ann");
        Assert.Equal(JoinOutcome.Spectating, room.Connect("owner", "Owner"));
        Assert.Equal(("ann", "Ann"), room.OnlyPersonFor("owner"));
        Assert.Null(room.OnlyPersonFor("ann"));                         // her own view is the ordinary one
        Assert.Equal(-1, seatSeen("owner"));
        Assert.True(seatSeen("ann") >= 0);
    }

    [Fact]
    public async Task WithoutBeingTheOwner_TheViewStaysTheWatchersOwn()
    {
        using var room = new BtRoom("WATCH", new() { QuickPlay = true });
        room.Connect("ann", "Ann");
        var watch = Watch();
        await watch.CheckAsync(room.Connect("somebody", "Somebody"));
        Assert.Equal(("somebody", null), (watch.Eyes(room, "somebody"), watch.Name(room, "somebody")));
    }

    [Fact]
    public void AGameBetweenPeople_IsNeverShown()
    {
        using var room = new BtRoom("WATCH", new());
        room.Connect("ann", "Ann");
        Assert.Null(room.OnlyPersonFor("owner")); // still waiting: others may join
        room.Connect("ben", "Ben");
        Assert.True(room.Start("ann"));
        Assert.Null(room.OnlyPersonFor("owner"));
        room.Disconnect("ben");                   // the computer plays for him, but he may come back
        Assert.Null(room.OnlyPersonFor("owner"));
    }
}
