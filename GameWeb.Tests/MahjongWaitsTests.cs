using GameWeb.Games.Mahjong;
using GameWeb.Games.Sichuan;
using GameWeb.Games.Taiwanese;

namespace GameWeb.Tests;

/// <summary>The waiting tiles shown at the Hong Kong, Taiwanese and Sichuan tables.</summary>
public class MahjongWaitsTests
{
    static List<int> P(string s) => Tiles.Parse(s);
    static int T(string s) => P(s)[0];

    const string Junk = "2468m2468p2468s";

    static MahjongGame HongKong(int minFaan, string dealer, string draw)
    {
        var g = new MahjongGame(new MjSettings { MinFaan = minFaan });
        g.StartWithTiles([P(dealer), P(Junk + "1z"), P(Junk + "2z"), P(Junk + "3z")], [T(draw), .. Enumerable.Repeat(T("4z"), 40)]);
        return g;
    }

    [Fact]
    public void HongKong_ShowsWaitsWithTilesLeft()
    {
        var g = HongKong(0, "123m456p789s11z55z", "9m");
        Assert.Empty(g.WaitsOf(0).Now());   // holds 14: must discard first
        Assert.Equal([T("1z"), T("5z")], g.WaitsOf(0).AfterDiscard()[T("9m")].Select(w => w.Tile));
        Assert.True(g.Apply(0, new MjAction(MjActionType.Discard, T("9m"))));
        var waits = g.WaitsOf(0).Now();
        Assert.Equal([T("1z"), T("5z")], waits.Select(w => w.Tile));
        Assert.All(waits, w => Assert.Equal((2, MjWaitWin.Any), (w.Left, w.Win)));   // someone's hidden East isn't given away
        Assert.Empty(g.WaitsOf(1).Now());
    }

    [Fact]
    public void HongKong_MarksWaitsBelowTheMinimum()
    {
        // Concealed + dragon pung = 2 faan, 3 if self-drawn; the North pung is worth nothing to the dealer: 1, or 2.
        var g = HongKong(3, "123m456p789s44z55z", "9m");
        var waits = g.WaitsOf(0).AfterDiscard()[T("9m")].ToDictionary(w => w.Tile, w => w.Win);
        Assert.Equal(MjWaitWin.SelfDraw, waits[T("5z")]);
        Assert.Equal(MjWaitWin.None, waits[T("4z")]);
    }

    [Fact]
    public void HongKong_ThirteenOrphans_WaitsOnThirteen()
    {
        var g = HongKong(3, "19m19p19s1234567z", "5m");
        var waits = g.WaitsOf(0).AfterDiscard()[T("5m")];
        Assert.Equal(13, waits.Count);
        Assert.All(waits, w => Assert.Equal((3, MjWaitWin.Any), (w.Left, w.Win)));
    }

    [Fact]
    public void HongKong_AWaitForAFifthTile_IsNoWait()
    {
        var g = HongKong(0, "1111m234p567p789s", "9m");
        Assert.DoesNotContain(T("1m"), g.WaitsOf(0).AfterDiscard().GetValueOrDefault(T("9m"), []).Select(w => w.Tile));
    }

    [Fact]
    public void Taiwanese_WaitsWithSixteenTiles()
    {
        var g = new TwGame(new TwSettings(), new Random(1));
        g.StartWithTiles([P("123m456m789m123p456p7s"), P(Junk + "111z"), P(Junk + "222z"), P(Junk + "333z")],
            [T("9s"), .. Enumerable.Repeat(T("4z"), 60)]);
        var after = g.WaitsOf(0).AfterDiscard();
        Assert.Equal([T("7s")], after[T("9s")].Select(w => w.Tile));
        Assert.Equal([T("9s")], after[T("7s")].Select(w => w.Tile));
    }

    static ScGame Sichuan(string dealer, string draw, int missing)
    {
        var g = new ScGame(new ScSettings());
        g.StartWithTiles([P(dealer), P("1122334455667m"), P("1122334455667m"), P("1122334455667p")],
            [T(draw), .. Enumerable.Repeat(T("8p"), 40)], [missing, 2, 2, 2]);
        return g;
    }

    [Fact]
    public void Sichuan_SevenPairs_AndTheMissingSuit()
    {
        var after = Sichuan("1133557799m11p3p", "9p", 2).WaitsOf(0).AfterDiscard();
        Assert.Equal([T("3p")], after[T("9p")].Select(w => w.Tile));
        // Still holding a tile of the missing suit: not ready.
        Assert.Empty(Sichuan("123456789m11p5s6s", "9p", 2).WaitsOf(0).AfterDiscard());
    }

    /// <summary>Whenever a win is offered, the tile was among the waits shown, and marked as winnable that way.</summary>
    [Theory]
    [InlineData(0)]
    [InlineData(3)]
    public void HongKong_EveryOfferedWin_WasShown(int minFaan)
    {
        int wins = 0;
        for (int seed = 0; seed < 25; seed++)
        {
            var g = new MahjongGame(new MjSettings { MinFaan = minFaan, Rounds = 1 }, new Random(seed));
            var rng = new Random(seed);
            g.StartMatch();
            for (int step = 0; step < 900 && g.Phase is not (MjPhase.HandOver or MjPhase.MatchOver); step++)
            {
                if (g.Phase == MjPhase.Turn)
                {
                    Assert.True(g.Apply(g.CurrentSeat, MahjongBot.Decide(g, g.CurrentSeat, MjLevel.Medium, rng)));
                    continue;
                }
                foreach (int s in g.PendingClaimSeats().ToList())
                {
                    if (g.GetClaimOptions(s) is not { } o) continue;
                    var shown = g.WaitsOf(s).Now().FirstOrDefault(w => w.Tile == o.Tile);
                    if (g.Phase == MjPhase.Claim && shown?.Win == MjWaitWin.Any) Assert.True(o.Win);
                    if (o.Win)
                    {
                        wins++;
                        Assert.NotNull(shown);
                        if (g.Phase == MjPhase.Claim && g.Log.Count > 6) Assert.Equal(MjWaitWin.Any, shown.Win);
                    }
                    Assert.True(g.Apply(s, MahjongBot.Decide(g, s, MjLevel.Medium, rng)));
                }
            }
        }
        Assert.True(wins > 3, $"only {wins} wins");
    }
}
