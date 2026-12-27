using GameWeb.Games.Mahjong;
using GameWeb.Games.Riichi;

namespace GameWeb.Tests;

public class RiichiScoringTests
{
    /// <summary>Scores a closed hand: "tiles" is the 14 concealed tiles including the winning one.</summary>
    static RcScore? Score(string tiles, string win, bool tsumo = false, bool riichi = false, int seatWind = 1, int roundWind = 0,
        IReadOnlyList<RcMeld>? melds = null, string dora = "", bool ippatsu = false)
    {
        var ids = RcTiles.Parse(tiles);
        return RcScoring.Evaluate(new RcWinContext
        {
            Concealed = RcTiles.KindCounts(ids),
            Melds = melds ?? [],
            WinKind = RcTiles.Kind(RcTiles.Parse(win)[0]),
            SelfDrawn = tsumo,
            Riichi = riichi,
            Ippatsu = ippatsu,
            SeatWind = seatWind,
            RoundWind = roundWind,
            Dora = dora.Length == 0 ? [] : Tiles.Parse(dora),
            RedFives = ids.Count(RcTiles.IsRed),
        });
    }

    static RcMeld Open(MeldType type, string tiles)
    {
        var ids = RcTiles.Parse(tiles, new int[34]);
        var kinds = ids.Select(RcTiles.Kind).ToList();
        return new RcMeld(type, kinds.Min(), ids, false);
    }

    static bool Has(RcScore s, RcYaku y) => s.Items.Any(i => i.Yaku == y);

    [Theory]
    [InlineData(1, 30, false, 1000)]
    [InlineData(2, 30, false, 2000)]
    [InlineData(3, 30, false, 3900)]
    [InlineData(4, 30, false, 7700)]
    [InlineData(1, 40, false, 1300)]
    [InlineData(2, 40, false, 2600)]
    [InlineData(3, 40, false, 5200)]
    [InlineData(4, 40, false, 8000)]
    [InlineData(2, 25, false, 1600)]
    [InlineData(3, 60, false, 7700)]
    [InlineData(3, 70, false, 8000)]
    [InlineData(1, 30, true, 1500)]
    [InlineData(3, 30, true, 5800)]
    [InlineData(4, 30, true, 11600)]
    [InlineData(6, 30, false, 12000)]
    [InlineData(8, 30, false, 16000)]
    [InlineData(11, 30, false, 24000)]
    [InlineData(13, 30, false, 32000)]
    [InlineData(5, 30, true, 12000)]
    public void RonPointsFollowTheTable(int han, int fu, bool dealer, int points) =>
        Assert.Equal(points, RcScoring.RonPoints(RcScoring.Basic(han, fu).Basic, dealer));

    [Theory]
    [InlineData(1, 30, 300, 500)]
    [InlineData(2, 20, 400, 700)]
    [InlineData(3, 30, 1000, 2000)]
    [InlineData(4, 30, 2000, 3900)]
    [InlineData(5, 30, 2000, 4000)]
    public void TsumoPointsFollowTheTable(int han, int fu, int fromOthers, int fromDealer)
    {
        var (d, o) = RcScoring.TsumoPoints(RcScoring.Basic(han, fu).Basic, winnerIsDealer: false);
        Assert.Equal(fromDealer, d);
        Assert.Equal(fromOthers, o);
    }

    [Fact]
    public void PinfuTsumoIsTwentyFu()
    {
        var s = Score("234m567m345p678s99p", "2m", tsumo: true)!;
        Assert.True(Has(s, RcScoring.Y.Pinfu));
        Assert.True(Has(s, RcScoring.Y.Tsumo));
        Assert.Equal(2, s.Han);
        Assert.Equal(20, s.Fu);
    }

    [Fact]
    public void PinfuRonIsThirtyFu()
    {
        var s = Score("234m567m345p678s99p", "2m")!;
        Assert.Equal(1, s.Han);
        Assert.Equal(30, s.Fu);
        Assert.Equal(1000, RcScoring.RonPoints(s.Basic, false));
    }

    [Fact]
    public void KanchanAndConcealedTerminalTripletAddFu()
    {
        // 20 base + 10 closed ron + 8 concealed 999p + 2 kanchan = 40.
        var s = Score("123m456m999p123s77s", "2s", riichi: true)!;
        Assert.False(Has(s, RcScoring.Y.Pinfu));
        Assert.Equal(1, s.Han);
        Assert.Equal(40, s.Fu);
        Assert.Equal(1300, RcScoring.RonPoints(s.Basic, false));
    }

    [Fact]
    public void ATripletFinishedOnADiscardCountsAsOpen()
    {
        // Shanpon wait on 5s and 7s with two other concealed triplets.
        var tsumo = Score("111m333p555s789s77s", "5s", tsumo: true, riichi: true)!;
        Assert.True(Has(tsumo, RcScoring.Y.Sanankou));
        var ron = Score("111m333p555s789s77s", "5s", riichi: true)!;
        Assert.False(Has(ron, RcScoring.Y.Sanankou));
    }

    [Fact]
    public void NoYakuIsNoWin()
    {
        // Open chi, no value tiles, terminals in hand: nothing scores.
        var melds = new[] { Open(MeldType.Chow, "123m") };
        Assert.Null(Score("456m999p123s77s", "2s", melds: melds));
    }

    [Fact]
    public void OpenTanyaoCounts()
    {
        var melds = new[] { Open(MeldType.Chow, "234m") };
        var s = Score("567m345p678s66s", "3p", melds: melds)!;
        Assert.True(Has(s, RcScoring.Y.Tanyao));
        Assert.Equal(1, s.Han);
        Assert.Equal(30, s.Fu);   // an open hand with no fu counts 30
    }

    [Fact]
    public void SevenPairsIsTwentyFiveFu()
    {
        var s = Score("1133m5577p2288s11z", "1z")!;
        Assert.True(Has(s, RcScoring.Y.SevenPairs));
        Assert.Equal(25, s.Fu);
        Assert.Equal(2, s.Han);
        Assert.Equal(1600, RcScoring.RonPoints(s.Basic, false));
    }

    [Theory]
    [InlineData("123m123p123s789s55z", "5z", "sanshoku", 2)]
    [InlineData("123m456m789m234p11z", "1z", "ittsu", 2)]
    [InlineData("123m789m123p999s11z", "1z", "chanta", 2)]
    [InlineData("123m789m123p999s11p", "1p", "junchan", 3)]
    [InlineData("112233m456p789s22z", "2z", "iipeikou", 1)]
    [InlineData("112233m445566p77z", "7z", "ryanpeikou", 3)]
    [InlineData("123m456m789m11z222z", "1z", "honitsu", 3)]
    [InlineData("1112345678m99m22m", "2m", "chinitsu", 6)]
    public void ClosedYaku(string tiles, string win, string key, int han)
    {
        var s = Score(tiles, win)!;
        var item = s.Items.First(i => i.Yaku.Key == key);
        Assert.Equal(han, item.Han);
    }

    [Fact]
    public void OpenHandsLoseAHanOnSomeYaku()
    {
        var melds = new[] { Open(MeldType.Chow, "123m") };
        var s = Score("456m789m555z11z", "1z", melds: melds)!;   // ittsu 1 open, honitsu 2 open, red dragon 1
        Assert.Equal(1, s.Items.First(i => i.Yaku == RcScoring.Y.Ittsu).Han);
        Assert.Equal(2, s.Items.First(i => i.Yaku == RcScoring.Y.Honitsu).Han);
        Assert.True(Has(s, RcScoring.Y.Red));
    }

    [Fact]
    public void ValueTripletsAndWinds()
    {
        // Seat East (0) in the East round: an East triplet counts twice.
        var s = Score("111z234m567p789s55p", "5p", seatWind: 0, roundWind: 0)!;
        Assert.True(Has(s, RcScoring.Y.SeatWind));
        Assert.True(Has(s, RcScoring.Y.RoundWind));
    }

    [Fact]
    public void DoraRedFivesAndUraAreCounted()
    {
        var s = Score("234m406m345p678s99p", "2m", riichi: true, dora: "6m")!;
        Assert.Equal(1, s.Items.First(i => i.Yaku == RcScoring.Y.Dora).Han);
        Assert.Equal(1, s.Items.First(i => i.Yaku == RcScoring.Y.RedDora).Han);
    }

    [Theory]
    [InlineData("9m", "1m")]
    [InlineData("4z", "1z")]
    [InlineData("3z", "4z")]
    [InlineData("7z", "6z")]
    [InlineData("6z", "5z")]
    [InlineData("5z", "7z")]
    public void IndicatorsPointToTheNextTile(string indicator, string dora) =>
        Assert.Equal(Tiles.Parse(dora)[0], RcTiles.DoraFrom(Tiles.Parse(indicator)[0]));

    [Theory]
    [InlineData("19m19p19s1234567z1z", "1z", "kokushi")]
    [InlineData("555z666z777z123m44p", "4p", "daisangen")]
    [InlineData("111z222z333z444z55m", "5m", "daisuushii")]
    [InlineData("111z222z333z55z666z", "5z", "tsuuiisou")]
    [InlineData("1112345678999m5m", "5m", "chuuren")]
    [InlineData("22334466888s666z", "6z", "ryuuiisou")]
    public void Yakuman(string tiles, string win, string key)
    {
        var s = Score(tiles, win)!;
        Assert.True(s.Yakuman >= 1);
        Assert.Contains(s.Items, i => i.Yaku.Key == key);
        Assert.Equal(32000, RcScoring.RonPoints(s.Basic, false) / s.Yakuman);
    }

    [Fact]
    public void FourConcealedTripletsNeedsATsumoOrAPairWait()
    {
        var tsumo = Score("111m333p555s777s99m", "7s", tsumo: true)!;
        Assert.Contains(tsumo.Items, i => i.Yaku == RcScoring.Y.Suuankou);
        // Won on a discard with a shanpon wait: three concealed triplets and all triplets instead.
        var ron = Score("111m333p555s777s99m", "7s")!;
        Assert.Equal(0, ron.Yakuman);
        Assert.True(Has(ron, RcScoring.Y.Sanankou));
        Assert.True(Has(ron, RcScoring.Y.Toitoi));
    }

    [Fact]
    public void CountedYakumanAtThirteenHan()
    {
        Assert.Equal(RcLimit.CountedYakuman, RcScoring.Basic(13, 30).Limit);
        Assert.Equal(8000, RcScoring.Basic(14, 30).Basic);
    }
}

public class RiichiGameTests
{
    /// <summary>Builds a hand: hands and live wall in notation, sharing one supply so every tile is unique.</summary>
    static RcGame Deal(string[] hands, string live, int dealer = 0, int honba = 0, int sticks = 0)
    {
        var used = new int[34];
        var hs = hands.Select(h => RcTiles.Parse(h, used)).ToArray();
        var wall = RcTiles.Parse(live, used);
        var dead = RcTiles.Parse("1111s", used);   // 1s is kept out of every test hand; the indicator shows 1s, so 2s is dora
        var g = new RcGame(new RcSettings(), new Random(1));
        foreach (var p in g.Players) p.Score = RcSettings.StartPoints;
        g.StartWithTiles(hs, wall, dead, dealer, honba, sticks);
        return g;
    }

    static int Id(RcGame g, int seat, string tile) => g.Players[seat].Hand.First(t => RcTiles.Kind(t) == Tiles.Parse(tile)[0]);

    static void Discard(RcGame g, int seat, string tile)
    {
        Assert.True(g.Apply(seat, new RcAction(RcActionType.Discard, Id(g, seat, tile))));
        PassAll(g);
    }

    static void PassAll(RcGame g)
    {
        foreach (var s in g.PendingClaimSeats().ToList()) g.Apply(s, new RcAction(RcActionType.Pass));
    }

    /// <summary>Not ready: the dealer in most tests.</summary>
    const string Noten = "1357m2468p3579s4z";
    /// <summary>Ready on 7s (kanchan), all simples so it has a yaku.</summary>
    const string Waiting = "234m567m345p68s55p";
    const string Honours = "1111z2222z3333z4z";
    const string Honours2 = "5555z6666z7777z9s";

    [Fact]
    public void RonOnADiscardPaysFromTheDiscarder()
    {
        var g = Deal([Noten, Waiting, Honours, Honours2], "7s");
        Assert.True(g.Apply(0, new RcAction(RcActionType.Discard, Id(g, 0, "7s"))));
        Assert.True(g.GetClaimOptions(1)!.Ron);
        Assert.True(g.Apply(1, new RcAction(RcActionType.Ron)));
        PassAll(g);
        var r = g.LastResult!;
        Assert.Single(r.Wins);
        Assert.Equal(1, r.Wins[0].Winner);
        Assert.Equal(-r.Wins[0].Points, r.Delta[0]);
        Assert.Equal(0, r.Delta.Sum());
    }

    [Fact]
    public void PassingAWinningTileIsFuritenUntilYourNextDiscard()
    {
        var g = Deal([Noten, Waiting, "1111z2222z3333z7s", Honours2], "4z4z4z");
        Discard(g, 0, "4z");                       // seat 1 draws 4z
        Discard(g, 1, "4z");                       // seat 2 draws 4z
        Assert.True(g.Apply(2, new RcAction(RcActionType.Discard, Id(g, 2, "7s"))));
        Assert.True(g.GetClaimOptions(1)!.Ron);
        Assert.True(g.Apply(1, new RcAction(RcActionType.Pass)));
        PassAll(g);
        Assert.True(g.Players[1].TempFuriten);
        Assert.True(g.IsFuriten(1));
    }

    [Fact]
    public void YourOwnDiscardOfAWinningTileIsPermanentFuriten()
    {
        var g = Deal([Noten, "234m567m345p678s5p", Honours, Honours2], "4z5p");
        Discard(g, 0, "4z");    // seat 1 draws 5p (a complete hand), then breaks it by discarding 8s
        Discard(g, 1, "8s");    // 234m567m345p67s55p: ready on 5s or 8s, and 8s is in their own discards
        Assert.Contains(Tiles.Parse("8s")[0], g.Waits(1));
        Assert.True(g.IsFuriten(1));
    }

    [Fact]
    public void RiichiPutsAThousandOnTheTable()
    {
        var g = Deal([Noten, Waiting, Honours, Honours2], "4z4z8888m", sticks: 1);   // riichi needs four tiles left
        Discard(g, 0, "4z");    // seat 1 draws 4z: still ready after discarding it
        var opts = g.GetTurnOptions(1)!;
        Assert.Contains(opts.RiichiDiscards, t => RcTiles.Kind(t) == Tiles.Parse("4z")[0]);
        Assert.True(g.Apply(1, new RcAction(RcActionType.Riichi, Id(g, 1, "4z"))));
        PassAll(g);
        Assert.True(g.Players[1].Riichi);
        Assert.Equal(RcSettings.StartPoints - 1000, g.Players[1].Score);
        Assert.Equal(2, g.RiichiSticks);
    }

    [Fact]
    public void ExhaustiveDrawPaysTheReadyPlayers()
    {
        // One tile in the live wall: the dealer draws it, discards, and the hand ends.
        var g = Deal([Noten, Waiting, Honours, Honours2], "4z");
        Discard(g, 0, "4z");
        var r = g.LastResult!;
        Assert.Equal(RcDrawKind.Exhaustive, r.Draw);
        Assert.True(r.Tenpai[1]);
        Assert.False(r.Tenpai[0]);
        Assert.Equal(3000, r.Delta[1]);
        Assert.Equal(-1000, r.Delta[2]);
        Assert.Equal(0, r.Delta.Sum());
    }

    [Fact]
    public void TwoPlayersCanWinOnTheSameDiscard()
    {
        var g = Deal([Noten, Waiting, "234m567m340p68s66p", Honours2], "7s");
        Assert.True(g.Apply(0, new RcAction(RcActionType.Discard, Id(g, 0, "7s"))));
        Assert.True(g.Apply(1, new RcAction(RcActionType.Ron)));
        Assert.True(g.Apply(2, new RcAction(RcActionType.Ron)));
        PassAll(g);
        var r = g.LastResult!;
        Assert.Equal(2, r.Wins.Count);
        Assert.Equal(0, r.Delta.Sum());
        Assert.Equal(-(r.Wins[0].Points + r.Wins[1].Points), r.Delta[0]);
    }

    [Theory]
    [InlineData(RcLevel.Beginner)]
    [InlineData(RcLevel.Medium)]
    [InlineData(RcLevel.Difficult)]
    public void ComputerPlaysWholeMatches(RcLevel level)
    {
        for (int seed = 0; seed < 2; seed++)
        {
            var g = new RcGame(new RcSettings { Rounds = 1 }, new Random(seed));
            g.StartMatch();
            var rng = new Random(seed);
            for (int i = 0; i < 20000 && g.Phase != MjPhase.MatchOver; i++)
            {
                if (g.Phase == MjPhase.HandOver) { for (int s = 0; s < 4; s++) g.Apply(s, new RcAction(RcActionType.Ready)); continue; }
                if (g.Phase == MjPhase.Turn) { Assert.True(g.Apply(g.CurrentSeat, RcBot.Decide(g, g.CurrentSeat, level, rng))); continue; }
                foreach (var s in g.PendingClaimSeats().ToList()) Assert.True(g.Apply(s, RcBot.Decide(g, s, level, rng)));
            }
            Assert.Equal(MjPhase.MatchOver, g.Phase);
            Assert.Equal(4 * RcSettings.StartPoints, g.Players.Sum(p => p.Score));
        }
    }
}
