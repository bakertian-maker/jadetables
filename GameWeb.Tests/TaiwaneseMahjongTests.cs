using GameWeb.Games.Mahjong;
using GameWeb.Games.Taiwanese;
using static GameWeb.Games.Taiwanese.TwScoring;

namespace GameWeb.Tests;

public class TaiwaneseScoringTests
{
    static int K(string s) => Tiles.Parse(s)[0];
    static Meld Pung(string t, bool concealed = false) => new(MeldType.Pung, K(t), concealed);
    static Meld Kong(string t, bool concealed = false) => new(MeldType.Kong, K(t), concealed);
    static Meld Chow(string t) => new(MeldType.Chow, K(t), false);

    static TwScore? Score(string concealed, string win, Meld[]? melds = null, int[]? flowers = null, bool self = false,
        int seat = 1, int round = 0, TwBlessing blessing = TwBlessing.None, bool last = false, bool replacement = false, bool rob = false) =>
        TwScoring.Evaluate(new TwWinContext
        {
            Concealed = Tiles.ToCounts(Tiles.Parse(concealed)), Melds = melds ?? [], Flowers = flowers ?? [], WinTile = K(win),
            SelfDrawn = self, SeatWind = seat, PrevailingWind = round, Blessing = blessing, LastTile = last, Replacement = replacement, RobbingKong = rob,
        });

    static void Is(TwScore? s, params TwItem[] items)
    {
        Assert.NotNull(s);
        Assert.Equal(items.Select(i => i.Name).Order(), s.Items.Select(i => i.Name).Order());
        Assert.Equal(items.Sum(i => i.Tai), s.Total);
    }

    [Fact]
    public void FourteenTilesAreNotEnough_AndNoSpecialHands()
    {
        Assert.NotNull(Score("123m456m789m234p567p55s", "2p"));
        Assert.Null(Score("123m456m789m234p568p55s", "2p"));
        Assert.Null(Score("1133557799m1133557p", "7p"));
    }

    [Fact]
    public void AHandWithNothing_StillWins_WithZeroTai() =>
        Is(Score("123m456m234p55s", "2p", [Chow("7m"), Pung("8s")]));

    [Fact]
    public void AllChows_NeedsNoFlowers_NoHonours_ADiscard_AndTwoWaits()
    {
        Is(Score("123m456m789m234p55s", "2p", [Chow("5p")]), T.AllChows);
        Is(Score("123m456m789m234p55s", "2p", [Chow("5p")], flowers: [34]));                 // someone else's flower
        Is(Score("123m456m789m234p55s", "2p", [Chow("5p")], self: true), T.SelfDrawn);
        Is(Score("123m456m789m234p55s", "3p", [Chow("5p")]), T.SingleWait);                  // the middle of 2-4
        Is(Score("123m456m789m234p44z", "2p", [Chow("5p")]));                                // honour pair
    }

    [Fact]
    public void Concealed_One_SelfDrawn_One_Both_Three()
    {
        Is(Score("123m456m789m234p777s11s", "2p"), T.Concealed);
        Is(Score("123m456m234p777s11s", "2p", [Chow("7m")], self: true), T.SelfDrawn);
        Is(Score("123m456m789m234p777s11s", "2p", self: true), T.ConcealedSelfDrawn);
        // A concealed kong keeps the hand concealed.
        Is(Score("123m456m234p777s11s", "2p", [Kong("9m", true)]), T.Concealed);
    }

    [Fact]
    public void SingleWaits_AreWorthOne()
    {
        Is(Score("123m456m123p55s", "3p", [Chow("7m"), Pung("8s")]), T.SingleWait);          // 1-2 waiting on 3
        Is(Score("123m456m234p55s", "5s", [Chow("7m"), Pung("8s")]), T.SingleWait);          // the pair
        Is(Score("123m456m55s88s8s", "8s", [Chow("7m"), Chow("1p")]));                        // two pairs, two waits
    }

    [Fact]
    public void EverySetClaimed()
    {
        Meld[] m = [Chow("1m"), Chow("4m"), Pung("8p"), Chow("2s"), Pung("4z")];
        Is(Score("55s", "5s", m), T.AllMelded);
        Is(Score("55s", "5s", m, self: true), T.HalfMelded, T.SelfDrawn);
    }

    [Fact]
    public void ConcealedPungs_ADiscardDoesntCount()
    {
        Is(Score("111m444m777p234s66s", "2s", self: false), T.Concealed, T.ThreeConcealed);
        // The third pung is finished by a discard: only two are concealed.
        Is(Score("111m444m777p234s66s", "7p"), T.Concealed);
        Is(Score("111m444m777p234s66s", "7p", self: true), T.ConcealedSelfDrawn, T.ThreeConcealed);
        Is(Score("111m444m777p222s66s", "6s", [Pung("9s")]), T.AllPungs, T.FourConcealed, T.SingleWait);
        Is(Score("111m444m777p222s999s66s", "6s"), T.Concealed, T.AllPungs, T.FiveConcealed, T.SingleWait);
        Is(Score("111m444m222s66s", "6s", [Kong("7p", true), Pung("9s")]), T.AllPungs, T.FourConcealed, T.SingleWait);
    }

    [Fact]
    public void HonourPungs()
    {
        Is(Score("123m456m234p11s", "2p", [Pung("5z"), Pung("2z")], seat: 1), T.Dragon, T.SeatWind);
        Is(Score("123m456m234p11s", "2p", [Pung("5z"), Pung("1z")], seat: 0), T.Dragon, T.SeatWind, T.RoundWind);
        Is(Score("123m456m234p11s", "2p", [Pung("3z"), Pung("4z")], seat: 0));
    }

    [Fact]
    public void Dragons_AndWinds_DontCountTwice()
    {
        Is(Score("123m456s234p77z", "2p", [Pung("5z"), Pung("6z")]), T.SmallDragons);
        Is(Score("123m456s11p", "1m", [Pung("5z"), Pung("6z"), Pung("7z")]), T.BigDragons);
        Is(Score("123m456s44z", "1m", [Pung("1z"), Pung("2z"), Pung("3z")]), T.SmallWinds);
        Is(Score("123m11p", "1m", [Pung("1z"), Pung("2z"), Pung("3z"), Pung("4z")]), T.BigWinds);
        Is(Score("77z", "7z", [Pung("1z"), Pung("2z"), Pung("3z"), Pung("4z"), Pung("5z")]), T.AllMelded, T.AllHonours, T.BigWinds, T.Dragon);
    }

    [Fact]
    public void OneSuit()
    {
        Is(Score("123m456m22m", "1m", [Chow("7m"), Chow("5m"), Pung("3z")], seat: 0), T.MixedSuit);
        Is(Score("123m456m99m", "1m", [Chow("7m"), Chow("5m"), Chow("2m")], self: true), T.PureSuit, T.SelfDrawn);
    }

    [Fact]
    public void Flowers()
    {
        Meld[] m = [Pung("8s"), Chow("7m")];
        Is(Score("123m456m234p55s", "2p", m, [35], seat: 1), T.SeatFlower);
        Is(Score("123m456m234p55s", "2p", m, [35, 39], seat: 1), T.SeatFlower, T.SeatFlower);
        Is(Score("123m456m234p55s", "2p", m, [34, 36, 37], seat: 1));
        // The full set replaces your own flower in it.
        Is(Score("123m456m234p55s", "2p", m, [34, 35, 36, 37, 39], seat: 1), T.FlowerSet, T.SeatFlower);
    }

    [Fact]
    public void Circumstances()
    {
        Meld[] m = [Pung("8s"), Chow("7m")];
        Is(Score("123m456m234p55s", "2p", m, self: true, last: true), T.SelfDrawn, T.LastDraw);
        Is(Score("123m456m234p55s", "2p", m, last: true), T.LastDiscard);
        Is(Score("123m456m234p55s", "2p", m, self: true, replacement: true), T.SelfDrawn, T.Replacement);
        Is(Score("123m456m234p55s", "2p", m, rob: true), T.RobbingKong);
        Is(Score("123m456m789m234p777s11s", "2p", self: true, blessing: TwBlessing.Heaven), T.Heaven);
        Is(Score("123m456m789m234p777s11s", "2p", self: true, blessing: TwBlessing.Earth), T.Earth);
        Is(Score("123m456m789m234p777s11s", "2p", blessing: TwBlessing.Man), T.Man);
    }

    [Fact]
    public void FiveSetShanten_MatchesTheSlowSearch()
    {
        var rng = new Random(7);
        for (int i = 0; i < 400; i++)
        {
            int melds = rng.Next(0, 5);
            // One or two suits only half of the time: that is where five sets in one suit can happen.
            int range = i % 2 == 0 ? 34 : 12;
            var counts = new int[34];
            for (int n = 0; n < 16 - 3 * melds;)
            {
                int k = rng.Next(range);
                if (counts[k] < 4) { counts[k]++; n++; }
            }
            Assert.Equal(HandAnalyzer.ShantenReference(counts, melds, 5), HandAnalyzer.Shanten(counts, melds, 5));
        }
        Assert.Equal(-1, HandAnalyzer.Shanten(Tiles.ToCounts(Tiles.Parse("111222333444555m66m")), 0, 5));
        Assert.Equal(0, HandAnalyzer.Shanten(Tiles.ToCounts(Tiles.Parse("111222333444555m6m")), 0, 5));
    }
}

public class TaiwaneseGameTests
{
    static List<int> H(string s) => Tiles.Parse(s);
    static MjAction A(MjActionType t, string? tile = null) => new(t, tile is null ? -1 : H(tile)[0]);

    // No hand can use another's tiles by accident: scattered, sixteen each.
    const string Junk1 = "147m258p369s1234567z", Junk2 = "258m369p147s1234567z", Junk3 = "369m147p258s1234567z";

    static List<int> Wall(string draws, string back = "") =>
        [.. H(draws), .. Enumerable.Repeat(Tiles.North, TwGame.Reserve), .. H(back).AsEnumerable().Reverse()];

    static TwGame Start(string h0, string h1, string h2, string h3, List<int> wall, int dealer = 0, int streak = 0)
    {
        var g = new TwGame(new TwSettings());
        g.StartWithTiles([H(h0), H(h1), H(h2), H(h3)], wall, dealer, streak);
        return g;
    }

    [Fact]
    public void Deal_SixteenEach_DealerSeventeen_FlowersLaidOut()
    {
        for (int seed = 0; seed < 50; seed++)
        {
            var g = new TwGame(new TwSettings(), new Random(seed));
            g.StartMatch();
            if (g.Phase == MjPhase.HandOver) continue;
            Assert.Equal([17, 16, 16, 16], g.Players.Select(p => p.Hand.Count));
            Assert.All(g.Players, p => Assert.DoesNotContain(p.Hand, TwTiles.IsFlower));
            Assert.Equal(144 - 65 - 16 - g.Players.Sum(p => p.Flowers.Count), g.WallCount);
        }
    }

    [Fact]
    public void DealerWins_OnDealtTiles_Heaven_EveryonePaysBaseTaiAndDealer()
    {
        var g = Start("123m456m789m234p777s1s", Junk1, Junk2, Junk3, Wall("1s9m"));
        Assert.True(g.Apply(0, A(MjActionType.SelfDrawWin)));
        // 3 base + 24 + dealer 1, from each of three.
        Assert.Equal([84, -28, -28, -28], g.LastResult!.Delta);
        Assert.Equal(1, g.LastResult.DealerTai);
    }

    [Fact]
    public void DiscardWin_OnlyTheDiscarderPays_DealerTaiOnlyWithTheDealer()
    {
        // Seat 2 waits on 5s; the dealer (streak 2) throws it. Man: a win before the first turn.
        var g = Start(Junk1, Junk2, "123m456m789m234p777s5s", Junk3, Wall("5s"), streak: 2);
        Assert.True(g.Apply(0, A(MjActionType.Discard, "5s")));
        Assert.True(g.GetClaimOptions(2)!.Win);
        while (g.PendingClaimSeats().Any(s => s != 2)) g.Apply(g.PendingClaimSeats().First(s => s != 2), A(MjActionType.Pass));
        Assert.True(g.Apply(2, A(MjActionType.Win)));
        // 3 base + 8 (man) + 1 (one tile) + dealer 1 + 2×2.
        Assert.Equal([-17, 0, 17, 0], g.LastResult!.Delta);
        for (int s = 0; s < 4; s++) g.Apply(s, A(MjActionType.Ready));
        Assert.Equal(1, g.Dealer);
        Assert.Equal(0, g.Streak);
    }

    [Fact]
    public void SelfDraw_ByAnother_OnlyTheDealerPaysMore()
    {
        var g = Start(Junk1, "123m456m789m234p777s5s", Junk2, Junk3, Wall("9m5s"), streak: 1);
        g.Apply(0, A(MjActionType.Discard, "1z"));
        while (g.Phase == MjPhase.Claim) g.Apply(g.PendingClaimSeats().First(), A(MjActionType.Pass));
        Assert.Equal(1, g.CurrentSeat);
        Assert.True(g.Apply(1, A(MjActionType.SelfDrawWin)));
        // 3 + 16 (earth) + 1 (one tile) = 20; the dealer adds 1 + 2.
        Assert.Equal([-23, 63, -20, -20], g.LastResult!.Delta);
    }

    [Fact]
    public void TwoWinners_TheFirstInTurnOrderTakesIt()
    {
        var g = Start(Junk1, "123m456m789m234p777s5s", Junk2, "123p456p789p234m888s5s", Wall("5s"));
        g.Apply(0, A(MjActionType.Discard, "5s"));
        g.Apply(3, A(MjActionType.Win));
        Assert.Equal(MjPhase.Claim, g.Phase);
        g.Apply(1, A(MjActionType.Win));
        while (g.Phase == MjPhase.Claim) g.Apply(g.PendingClaimSeats().First(), A(MjActionType.Pass));
        Assert.Equal(1, g.LastResult!.Winner);
    }

    [Fact]
    public void TheLastSixteenTiles_AreNeverDrawn_AndTheDealerDealsAgain()
    {
        var g = Start(Junk1, Junk2, Junk3, Junk1, Wall("9m9p"));
        Assert.Equal(1, g.WallCount);
        while (g.Phase != MjPhase.HandOver)
        {
            if (g.Phase == MjPhase.Turn) g.Apply(g.CurrentSeat, new MjAction(MjActionType.Discard, g.DrawnTile!.Value));
            else g.Apply(g.PendingClaimSeats().First(), A(MjActionType.Pass));
        }
        Assert.True(g.LastResult!.IsDraw);
        for (int s = 0; s < 4; s++) g.Apply(s, A(MjActionType.Ready));
        Assert.Equal(0, g.Dealer);
        Assert.Equal(1, g.Streak);
        Assert.Equal(3, g.DealerTai);
    }

    [Fact]
    public void ADrawnFlower_IsLaidOut_AndReplacedFromTheBack()
    {
        var wall = Wall("", "9p");
        wall.Insert(0, TwTiles.FirstFlower + 2);
        var g = Start(Junk1, Junk2, Junk3, Junk1, wall);
        Assert.Equal([36], g.Players[0].Flowers);
        Assert.Equal(H("9p")[0], g.DrawnTile);
        Assert.Equal(17, g.Players[0].Hand.Count);
    }

    [Fact]
    public void EightFlowers_WinAtOnce_AsASelfDraw()
    {
        var hand = H("147m258p69s").Concat(Enumerable.Range(34, 8)).ToList();
        var g = new TwGame(new TwSettings());
        g.StartWithTiles([hand, H(Junk1), H(Junk2), H(Junk3)], Wall("9m", "1111p2222s"));
        Assert.Equal(MjPhase.HandOver, g.Phase);
        Assert.True(g.LastResult!.ByFlowers);
        Assert.Equal([36, -12, -12, -12], g.LastResult.Delta);
    }

    [Fact]
    public void SevenFlowers_TakeTheEighth_FromWhoeverDrawsIt()
    {
        var hand = H("147m258p369s").Concat(Enumerable.Range(34, 7)).ToList();
        var g = new TwGame(new TwSettings());
        var wall = Wall("9m", "1111p222s");
        wall.Insert(1, 41);
        g.StartWithTiles([H(Junk1), H(Junk2), hand, H(Junk3)], wall);
        Assert.Equal(MjPhase.Turn, g.Phase);
        g.Apply(0, A(MjActionType.Discard, "1z"));
        while (g.Phase == MjPhase.Claim) g.Apply(g.PendingClaimSeats().First(), A(MjActionType.Pass));
        Assert.Equal(MjPhase.HandOver, g.Phase);
        Assert.Equal(2, g.LastResult!.Winner);
        Assert.Equal(1, g.LastResult.Discarder);
        Assert.Equal([0, -11, 11, 0], g.LastResult.Delta);
    }

    [Fact]
    public void AddedKong_CanBeRobbed()
    {
        // Seat 0 pungs 5s, then adds the fourth while seat 1 waits on it.
        var g = Start("55s147m258p1234567z3m", "123m456m789m234p34s77s", Junk3, Junk2, Wall("9m9m9m5s9m9m9m5s9p"));
        Assert.Equal(17, g.Players[0].Hand.Count);
        void PassAll() { while (g.Phase is MjPhase.Claim or MjPhase.RobKong) g.Apply(g.PendingClaimSeats().First(), A(MjActionType.Pass)); }
        for (int i = 0; i < 3; i++) { g.Apply(g.CurrentSeat, new MjAction(MjActionType.Discard, g.DrawnTile!.Value)); PassAll(); }
        Assert.Equal(3, g.CurrentSeat);
        g.Apply(3, A(MjActionType.Discard, "5s"));
        foreach (var s in g.PendingClaimSeats().ToList()) g.Apply(s, A(s == 0 ? MjActionType.Pung : MjActionType.Pass));
        Assert.Equal(0, g.CurrentSeat);
        g.Apply(0, A(MjActionType.Discard, "3m"));
        PassAll();
        while (g.CurrentSeat != 0) { g.Apply(g.CurrentSeat, new MjAction(MjActionType.Discard, g.DrawnTile!.Value)); PassAll(); }
        Assert.True(g.Apply(0, A(MjActionType.AddKong, "5s")));
        Assert.Equal(MjPhase.RobKong, g.Phase);
        Assert.True(g.Apply(1, A(MjActionType.Win)));
        Assert.Contains(T.RobbingKong, g.LastResult!.Score!.Items);
        Assert.Equal(0, g.LastResult.Discarder);
    }

    /// <summary>Whole matches between computer players: every tile accounted for, and points always add up to zero.</summary>
    [Fact]
    public void ComputerMatches_KeepEveryTile_AndEveryPoint()
    {
        int wins = 0, draws = 0;
        for (int seed = 0; seed < 6; seed++)
        {
            var g = new TwGame(new TwSettings(), new Random(seed));
            g.StartMatch();
            int guard = 0;
            while (g.Phase != MjPhase.MatchOver)
            {
                Assert.True(guard++ < 20000);
                if (g.Phase == MjPhase.HandOver)
                {
                    Assert.Equal(0, g.LastResult!.Delta.Sum());
                    if (g.LastResult.IsDraw) draws++; else wins++;
                    for (int s = 0; s < 4; s++) g.Apply(s, A(MjActionType.Ready));
                    continue;
                }
                int seat = g.Phase == MjPhase.Turn ? g.CurrentSeat : g.PendingClaimSeats().First();
                Assert.True(g.Apply(seat, TwBot.Decide(g, seat)));
                if (g.Phase == MjPhase.Turn)
                    for (int s = 0; s < 4; s++)
                    {
                        var p = g.Players[s];
                        Assert.Equal(s == g.CurrentSeat ? 17 : 16, p.Hand.Count + 3 * p.Melds.Count);
                    }
            }
            Assert.Equal(0, g.Players.Sum(p => p.Score));
        }
        Assert.True(wins > draws, $"{wins} wins, {draws} draws");
    }

    [Fact]
    public void Room_QuickPlay_StartsAndHidesTheOthersTiles()
    {
        var room = new TwRoom("TWTST", new TwRoomSettings { QuickPlay = true, TurnSeconds = 0 });
        room.Connect("p1", "One");
        var v = room.GetView("p1");
        Assert.True(v.Started);
        Assert.Equal(4, v.Seats.Count);
        if (v.Phase != MjPhase.HandOver) Assert.All(v.Seats.Where(s => s.Seat != v.MySeat), s => Assert.Null(s.Hand));
    }
}
