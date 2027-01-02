using GameWeb.Games.Archive;
using GameWeb.Games.ThreeKingdoms;
using GameWeb.Localization;

namespace GameWeb.Tests;

public class ThreeKingdomsTests
{
    const int Changan = 2, Wuwei = 6, Levy = 7, Hanzhong = 8, Jiange = 10, Chengdu = 11, Yongchang = 12, Jianning = 13, Fortune = 15, Jiangling = 17, Iron = 33, Salt = 34;

    /// <summary>A game with plain lords (powers off), seat 0 to move and empty hands.</summary>
    static TkGame New(int players = 3, bool powers = false, int rounds = 30, params TkLord[] lords)
    {
        for (int seed = 0; ; seed++)
        {
            var g = new TkGame(new TkSettings { Rounds = rounds, Powers = powers, Lords = lords.Length > 0 ? lords : Enum.GetValues<TkLord>().Take(players).ToArray() }, new Random(seed));
            if (g.Current != 0) continue;
            for (int s = 0; s < g.Players.Count; s++) { g.SetHand(s); g.SetMoney(s, 1500); }
            return g;
        }
    }

    static bool Do(TkGame g, TkActionType type, int a = -1, int b = -1) => g.Apply(g.Actor, new TkAction(type, a, b));

    [Fact]
    public void TheBoardIsAsPlanned()
    {
        Assert.Equal(TkBoard.Size, TkBoard.Spaces.Count);
        Assert.Equal(TkBoard.Size, TkRoute.Points.Count);
        Assert.All(TkBoard.Spaces.Select((s, i) => (s, i)), x => Assert.Equal(x.i, x.s.Index));
        Assert.Equal(22, TkBoard.Spaces.Count(s => s.IsCity));
        Assert.Equal(4, TkBoard.Spaces.Count(s => s.Kind == TkKind.Pass));
        Assert.Equal(16, TkCards.Deck().Count);
        Assert.Equal(14, TkCards.Events().Count);
        Assert.All(TkBoard.Spaces.Where(s => s.CanOwn), s => Assert.True(TkContent.Histories.ContainsKey(s.Index)));
        Assert.All(Enum.GetValues<TkCard>(), c => Assert.True(TkContent.Cards.ContainsKey(c)));
        Assert.All(Enum.GetValues<TkEvent>(), e => Assert.True(TkContent.Events.ContainsKey(e)));
    }

    [Theory]
    [InlineData(0, 20)] [InlineData(1, 70)] [InlineData(2, 170)] [InlineData(3, 290)] [InlineData(4, 450)]
    public void TollsFollowTheStage(int stage, int toll)
    {
        var g = New();
        g.Give(Chengdu, 1, stage);
        g.LandOn(0, Chengdu);
        if (g.Phase == TkPhase.TakeOver) Do(g, TkActionType.Decline);
        Assert.Equal((1500 - toll, 1500 + toll + g.SalaryOf(1)), (g.Players[0].Money, g.Players[1].Money));
    }

    [Fact]
    public void AWholeProvinceDoublesOpenCities_AndAMortgagedCityIsFree()
    {
        var g = New();
        g.Give(Yongchang, 1);
        Assert.Equal(5, g.TollOf(Yongchang, 7));
        g.Give(Jianning, 1);
        Assert.Equal(10, g.TollOf(Yongchang, 7));
        g.Give(Yongchang, 1, mortgaged: true);
        g.LandOn(0, Yongchang);
        Assert.Equal(1500, g.Players[0].Money);
    }

    [Fact]
    public void PassesAndWorksChargeByHowManyAreOwned()
    {
        var g = New();
        int[] passes = [10, 1, 20, 30], tolls = [25, 50, 100, 200];
        for (int i = 0; i < 4; i++) { g.Give(passes[i], 1); Assert.Equal(tolls[i], g.TollOf(Jiange, 7)); }
        g.Give(Salt, 1);
        Assert.Equal(36, g.TollOf(Salt, 9));
        g.Give(Iron, 1);
        Assert.Equal(90, g.TollOf(Salt, 9));
    }

    [Fact]
    public void BuyingAndDeclining()
    {
        var g = New();
        g.LandOn(0, Chengdu);
        Assert.Equal(TkPhase.Buy, g.Phase);
        Assert.False(g.Apply(1, new TkAction(TkActionType.Buy)));
        Assert.True(Do(g, TkActionType.Buy));
        Assert.Equal((0, 1300, 1), (g.OwnerOf(Chengdu), g.Players[0].Money, g.Current));
        g.LandOn(1, Hanzhong);
        Assert.True(Do(g, TkActionType.Decline));
        Assert.Equal(-1, g.OwnerOf(Hanzhong));
    }

    [Fact]
    public void BuildOneCityBeforeRolling_AndOneWhenLanding()
    {
        var g = New();
        g.Give(Chengdu, 0);
        g.Give(Hanzhong, 0);
        Assert.True(Do(g, TkActionType.Build, Chengdu));
        Assert.False(Do(g, TkActionType.Build, Hanzhong));
        Assert.Equal((1, 1400), (g.StageOf(Chengdu), g.Players[0].Money));
        g.LandOn(0, Chengdu);
        Assert.Equal(TkPhase.Upgrade, g.Phase);
        Assert.True(Do(g, TkActionType.Upgrade));
        Assert.Equal(2, g.StageOf(Chengdu));
    }

    [Fact]
    public void ACityHasOneSpecialBuilding_AndNeedsWallsFirst()
    {
        var g = New();
        g.Give(Chengdu, 0);
        Assert.False(Do(g, TkActionType.Construct, Chengdu, (int)TkBuilding.Market));
        g.Give(Chengdu, 0, 1);
        Assert.False(Do(g, TkActionType.Construct, Chengdu, (int)TkBuilding.None));
        Assert.False(Do(g, TkActionType.Construct, Chengdu, 9));
        Assert.True(Do(g, TkActionType.Construct, Chengdu, (int)TkBuilding.Market));
        Assert.Equal((TkBuilding.Market, 1400), (g.BuildingOf(Chengdu), g.Players[0].Money));
        Assert.False(Do(g, TkActionType.Build, Chengdu)); // one build a turn
        Assert.Equal(1400 + 200 + 100 + 100, g.WealthOf(0));
        g.Give(Hanzhong, 1, 1);
        Assert.False(g.CanHaveBuilding(0, Hanzhong));
    }

    [Fact]
    public void WhatTheSpecialBuildingsDo()
    {
        var g = New();
        g.Give(Chengdu, 1, 1);
        Assert.Equal(70, g.TollOf(Chengdu, 7));
        g.PutUp(Chengdu, TkBuilding.Tavern);
        Assert.Equal(70 + 200, g.TollOf(Chengdu, 7));

        g.PutUp(Chengdu, TkBuilding.Market);
        Assert.Equal((8, 0), (g.MarketsOf(1), g.MarketsOf(0)));

        g.PutUp(Chengdu, TkBuilding.MusicHouse);
        g.LandOn(0, Chengdu);
        Assert.Single(g.Players[1].Hand);

        g = New();
        foreach (int i in new[] { Chengdu, Hanzhong, Wuwei }) g.Give(i, 0, 1);
        Assert.Equal(0, g.RankOf(0));
        g.PutUp(Chengdu, TkBuilding.Housing);
        Assert.Equal((1, 3), (g.RankOf(0), g.CityCount(0)));
    }

    [Fact]
    public void ACityWonOverComesWithItsBuilding_AtItsPrice()
    {
        var g = New();
        g.Give(Chengdu, 1, 1);
        g.PutUp(Chengdu, TkBuilding.Market); // 200 + 100 + 100 spent
        g.LandOn(0, Chengdu);
        Assert.Equal(600, g.TakeOverCost(Chengdu));
        Assert.True(Do(g, TkActionType.TakeOver));
        Assert.Equal((0, TkBuilding.Market), (g.OwnerOf(Chengdu), g.BuildingOf(Chengdu)));
    }

    [Fact]
    public void BuildingDoesNotRestartTheClock_AndOutOfTimeRollsWithoutSpending()
    {
        using var room = new TkRoom("TEST3", new TkRoomSettings { QuickPlay = true, Lord = TkLord.CaoCao, Players = 2, TurnSeconds = 60 }, new Random(3));
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        room.Connect("me", "Me");
        var g = room.Game!;
        for (int i = 0; i < 400 && !(g.Actor == 0 && g.Phase == TkPhase.Roll); i++) { now = now.AddSeconds(1); room.TickNow(); }
        Assert.Equal((0, TkPhase.Roll), (g.Actor, g.Phase));
        g.Give(Chengdu, 0);
        double before = room.GetView("me").SecondsLeft!.Value;
        now = now.AddSeconds(20);
        Assert.True(room.Act("me", new TkAction(TkActionType.Mortgage, Chengdu)));
        Assert.Equal(before - 20, room.GetView("me").SecondsLeft!.Value, 1);
        int money = g.Players[0].Money, rolls = g.RollNumber;
        now = now.AddSeconds(41);
        room.TickNow();
        Assert.Equal((rolls + 1, money), (g.RollNumber, g.Players[0].Money));
    }

    [Fact]
    public void ACapitalNeedsTheWholeProvince_AndTwoIsTheMost()
    {
        var g = New();
        g.Give(Yongchang, 0, 3);
        Assert.False(g.CanUpgrade(0, Yongchang));
        g.Give(Jianning, 0, 3);
        Assert.True(g.CanUpgrade(0, Yongchang));
        g.Give(Changan, 0, 4);
        g.Give(35, 0, 4);
        Assert.False(g.CanUpgrade(0, Yongchang));
        Assert.Equal(3, g.RankOf(0));
        Assert.Equal(250, g.SalaryOf(0));
    }

    [Fact]
    public void ACityCanBeWonOverAfterPayingItsToll()
    {
        var g = New();
        g.Give(Chengdu, 1, 1);   // 200 + 100 spent: costs 450
        g.LandOn(0, Chengdu);
        Assert.Equal(TkPhase.TakeOver, g.Phase);
        Assert.True(Do(g, TkActionType.TakeOver));
        Assert.Equal((0, 1), (g.OwnerOf(Chengdu), g.StageOf(Chengdu)));
        Assert.Equal((1500 - 70 - 450, 1500 + 70 + 450 + g.SalaryOf(1)), (g.Players[0].Money, g.Players[1].Money));

        g = New();
        g.Give(Chengdu, 1, 3);
        g.LandOn(0, Chengdu);
        Assert.NotEqual(TkPhase.TakeOver, g.Phase);
    }

    [Fact]
    public void DoublesRollAgain_AndTheThirdGoesToTheDungeon()
    {
        var g = New();
        g.NextRoll(4, 5); // to the Dungeon by the main road, just visiting
        Assert.True(Do(g, TkActionType.TakeRoad, 0));
        g.Advance();
        Assert.False(g.Players[0].InDungeon);
        Assert.Equal(1, g.Current);

        g = New();
        g.SetMoney(0, 0);
        g.NextRoll(1, 1); // Chang'an, which they can't afford
        g.Advance();
        Assert.Equal((0, TkPhase.Roll), (g.Current, g.Phase));
        g.NextRoll(1, 1); // Tianshui or, over the mountains, the Dungeon
        Assert.True(Do(g, TkActionType.TakeRoad, 1));
        g.Advance();
        Assert.Equal((0, TkPhase.Roll), (g.Current, g.Phase));
        g.NextRoll(3, 3);
        Assert.True(g.Players[0].InDungeon);
        Assert.Equal((TkBoard.Dungeon, 1), (g.Players[0].Position, g.Current));
    }

    [Fact]
    public void AtAForkTheLordChoosesTheRoad()
    {
        Assert.Equal([3, 4, 5], TkBoard.Roads(2, 3)[0]);
        Assert.Equal([5, 10], TkBoard.Ends(2, 3));
        Assert.Equal([18, 20], TkBoard.Ends(Jiangling, 1));
        Assert.Equal([9], TkBoard.Ends(3, 6));
        Assert.Equal([23, 27], TkBoard.Ends(22, 1));           // 会稽: on to 建业, or by sea to 北平
        Assert.Equal([26, 32, 30, 28, 34], TkBoard.Ends(Jiangling, 9)); // the river and then the sea also ends on 32: offered once
        for (int from = 0; from < TkBoard.Size; from++)
            for (int steps = 1; steps <= 12; steps++)
            {
                Assert.All(TkBoard.Roads(from, steps), r => Assert.Equal(steps, r.Count));
                Assert.Equal(TkBoard.Ends(from, steps).Count, TkBoard.Ends(from, steps).Distinct().Count());
            }

        var g = New();
        g.NextRoll(1, 2);                       // passes Chang'an
        Assert.Equal((TkPhase.Fork, 2, 0), (g.Phase, g.Roads.Count, g.Players[0].Position));
        Assert.False(g.Advance());
        Assert.False(Do(g, TkActionType.TakeRoad, 2));
        Assert.True(Do(g, TkActionType.TakeRoad, 1));
        Assert.Equal([1, Changan, Hanzhong], g.Path);
        Assert.Contains(g.Log, e => e.Kind == TkLogKind.Shortcut && e.A == Changan);
        g.Advance();
        Assert.Equal((Hanzhong, TkPhase.Buy), (g.Players[0].Position, g.Phase));

        g = New();
        g.NextRoll(1, 2);
        g.Resign(0);
        Assert.Equal((1, TkPhase.Roll, 0), (g.Current, g.Phase, g.Roads.Count));
    }

    [Fact]
    public void EveryRoundIsAMonth_From184()
    {
        Assert.Equal((184, 1), TkText.MonthOf(1));
        Assert.Equal((184, 12), TkText.MonthOf(12));
        Assert.Equal((186, 6), TkText.MonthOf(30));
    }

    [Fact]
    public void WaysOutOfTheDungeon()
    {
        var g = New(2);
        g.LandOn(0, TkBoard.Huarong);
        Assert.True(g.Players[0].InDungeon);
        for (int turn = 1; turn <= 2; turn++)
        {
            g.LandOn(1, TkBoard.Dungeon, 4, 5);
            Assert.Equal(0, g.Current);
            g.NextRoll(1, 2);
            Assert.True(g.Players[0].InDungeon);
        }
        g.LandOn(1, TkBoard.Dungeon, 4, 5);
        int before = g.Players[0].Money;
        g.NextRoll(1, 2); // the third try: pay and move
        Assert.False(g.Players[0].InDungeon);
        Assert.Equal((before - 50, TkPhase.Moving), (g.Players[0].Money, g.Phase));

        g = New(2);
        g.LandOn(0, TkBoard.Huarong);
        g.LandOn(1, TkBoard.Dungeon);
        Assert.True(Do(g, TkActionType.PayBail));
        Assert.False(g.Players[0].InDungeon);
    }

    [Fact]
    public void AnswerCards()
    {
        var g = New();
        g.Give(Chengdu, 1, 2);
        g.SetHand(0, TkCard.EmptyFort);
        g.LandOn(0, Chengdu);
        Assert.Equal(TkPhase.Answer, g.Phase);
        Assert.True(Do(g, TkActionType.PlayCard, (int)TkCard.EmptyFort));
        Assert.Equal((1500, 1), (g.Players[0].Money, g.Current)); // and no taking over after an empty fort

        g = New();
        g.SetHand(0, TkCard.PlumsAhead);
        g.LandOn(0, Levy);
        Assert.True(Do(g, TkActionType.PlayCard, (int)TkCard.PlumsAhead));
        Assert.Equal(1500, g.Players[0].Money);

        g = New();
        g.SetHand(0, TkCard.ThreeVisits);
        g.LandOn(0, Chengdu);
        Assert.True(Do(g, TkActionType.PlayCard, (int)TkCard.ThreeVisits));
        Assert.Equal((1340, 0), (g.Players[0].Money, g.OwnerOf(Chengdu)));
    }

    [Fact]
    public void CardsBeforeRolling()
    {
        TkGame With(TkCard c, Action<TkGame>? setup = null)
        {
            var g = New();
            g.SetHand(0, c);
            setup?.Invoke(g);
            return g;
        }
        bool Play(TkGame g, TkCard c, int target = -1) => Do(g, TkActionType.PlayCard, (int)c, target);

        var g = With(TkCard.BorrowingArrows);
        Assert.True(Play(g, TkCard.BorrowingArrows));
        Assert.Equal((1600, 1450, 1450), (g.Players[0].Money, g.Players[1].Money, g.Players[2].Money));

        g = With(TkCard.RedCliffs, x => { x.Give(Chengdu, 1, 2); x.Give(35, 1, 4); });
        Assert.False(Play(g, TkCard.RedCliffs, 35));
        Assert.True(Play(g, TkCard.RedCliffs, Chengdu));
        Assert.Equal(1, g.StageOf(Chengdu));

        g = With(TkCard.EastWind);
        Assert.False(Play(g, TkCard.EastWind, 7));
        Assert.True(Play(g, TkCard.EastWind, 6));
        Assert.True(Do(g, TkActionType.TakeRoad, 0));
        g.Advance();
        Assert.Equal((Wuwei, TkPhase.Buy), (g.Players[0].Position, g.Phase));

        g = With(TkCard.GardenOath, x => x.Give(Chengdu, 1, 4));
        Assert.True(Play(g, TkCard.GardenOath, 1));
        g.LandOn(0, Chengdu);
        Assert.Equal(1500, g.Players[0].Money);

        g = With(TkCard.SelfWound, x => x.Give(Chengdu, 0, 3));
        Assert.True(Play(g, TkCard.SelfWound));
        g.LandOn(1, Chengdu);
        Assert.Equal(1500 - 100 + 580, g.Players[0].Money);
        Assert.False(g.Players[0].DoubleNextToll);

        g = With(TkCard.ChainedShips, x => x.Give(Chengdu, 0, 2));
        Assert.True(Play(g, TkCard.ChainedShips, (int)TkProvince.Yizhou));
        Assert.Equal(255, g.TollOf(Chengdu, 7));

        g = With(TkCard.WarOfWords, x => x.SetHand(1, TkCard.FivePasses));
        Assert.False(Play(g, TkCard.WarOfWords, 2));
        Assert.True(Play(g, TkCard.WarOfWords, 1));
        Assert.Equal([TkCard.FivePasses], g.Players[0].Hand);

        g = With(TkCard.FivePasses, x => x.Give(Jiange, 1));
        Assert.True(Play(g, TkCard.FivePasses));
        g.LandOn(0, Jiange);
        Assert.Equal(1500, g.Players[0].Money);

        g = With(TkCard.LoneRider);
        Assert.False(Play(g, TkCard.LoneRider));
    }

    [Fact]
    public void ALuredRivalActsOnTheNewSpace_ThenThePlayerStillRolls()
    {
        var g = New();
        g.LandOn(0, TkBoard.Dungeon);           // 0 waits at 9
        g.LandOn(1, Wuwei);
        Do(g, TkActionType.Buy);
        g.LandOn(2, 13);
        Do(g, TkActionType.Decline);
        Assert.Equal(0, g.Current);
        g.SetHand(0, TkCard.LuringTiger);
        g.Give(Jiange, 0);
        Assert.True(Do(g, TkActionType.PlayCard, (int)TkCard.LuringTiger, 2)); // from 13 back to 10
        g.Advance();
        Assert.Equal((Jiange, 1475), (g.Players[2].Position, g.Players[2].Money - g.SalaryOf(2)));
        Assert.Equal((0, 0, TkPhase.Roll), (g.Current, g.Actor, g.Phase));
    }

    public static TheoryData<TkEvent> AllEvents => new(Enum.GetValues<TkEvent>());

    [Theory, MemberData(nameof(AllEvents))]
    public void EveryEventResolves(TkEvent e)
    {
        var g = New();
        g.Give(Chengdu, 0, 2);
        g.SetMoney(1, 1600);
        g.NextEvent(e);
        g.LandOn(0, Fortune);
        Assert.Equal((TkPhase.Event, e), (g.Phase, g.OpenEvent!.Value));
        g.Advance();
        int money = g.Players[0].Money;
        switch (e)
        {
            case TkEvent.YellowTurbans: Assert.Equal(1450, money); break;
            case TkEvent.BumperHarvest: Assert.Equal(1600, money); break;
            case TkEvent.ImperialGift: Assert.Equal(1650, money); break;
            case TkEvent.MilitaryFarms: Assert.Equal(1520, money); break;
            case TkEvent.BirthdayBanquet: Assert.Equal(1560, money); break;
            case TkEvent.CallForTalent: Assert.Equal(0, g.UpgradeCostFor(0, Chengdu)); break;
            case TkEvent.SummonedToCourt: g.Advance(); Assert.Equal((0, 1700), (g.Players[0].Position, g.Players[0].Money)); break;
            case TkEvent.MarchOnLuoyang: g.Advance(); Assert.Equal((35, TkPhase.Buy), (g.Players[0].Position, g.Phase)); break;
            case TkEvent.LostAtHuarong: Assert.True(g.Players[0].InDungeon); break;
            case TkEvent.Plague: Assert.Equal(1450, money); break;
            case TkEvent.Flood: Assert.Equal(1, g.StageOf(Chengdu)); break;
            case TkEvent.Earthquake: Assert.Equal(1470, money); break;
            case TkEvent.SowingDiscord: Assert.True(money == 1600 && g.Players[1].Money - g.SalaryOf(1) == 1500); break;
        }
    }

    [Fact]
    public void RaisingMoney_ThenBankruptcy()
    {
        var g = New();
        g.Give(35, 1, 4); // toll 900
        g.Give(Chengdu, 0, 1);
        g.SetMoney(0, 800);
        g.LandOn(0, 35);
        Assert.Equal(TkPhase.Raise, g.Phase);
        Assert.False(Do(g, TkActionType.Mortgage, Chengdu)); // sell the stage first
        Assert.True(Do(g, TkActionType.SellUpgrade, Chengdu));
        Assert.True(Do(g, TkActionType.Mortgage, Chengdu));
        Assert.Equal((800 + 50 + 100 - 900, 1), (g.Players[0].Money, g.Current));

        g = New();
        g.Give(35, 1, 4);
        g.Give(Chengdu, 0);
        g.SetMoney(0, 100);
        g.LandOn(0, 35);
        Assert.True(g.Players[0].Out);
        Assert.Equal((-1, 1600), (g.OwnerOf(Chengdu), g.Players[1].Money - g.SalaryOf(1)));
        Assert.True(g.Resign(1));
        Assert.Equal([2], g.Winners);
        Assert.Equal(TkPhase.GameOver, g.Phase);
    }

    [Fact]
    public void ResigningWhileACityIsOnOffer()
    {
        var g = New();
        g.Give(Chengdu, 1, 1);
        g.LandOn(0, Chengdu);
        Assert.Equal(TkPhase.TakeOver, g.Phase);
        g.Resign(1);
        Assert.Equal((2, TkPhase.Roll), (g.Current, g.Phase));
    }

    [Fact]
    public void LordsPowers()
    {
        var g = New(4, true, 30, TkLord.CaoCao, TkLord.LiuBei, TkLord.LuBu, TkLord.SunQuan);
        Assert.Equal(180, g.SalaryOf(0));
        Assert.Equal(75, g.UpgradeCostFor(1, Chengdu));
        g.Give(Chengdu, 2, 3);
        Assert.Equal(375, g.TollOf(Chengdu, 7));
        g = New(2, true, 30, TkLord.SunQuan, TkLord.ZhugeLiang);
        Do(g, TkActionType.Roll);
        Assert.Equal(TkPhase.Reroll, g.Phase);
        Assert.True(Do(g, TkActionType.Reroll));
        Assert.Equal(TkPhase.Fork, g.Phase); // any roll from the Court reaches or passes Chang'an, except a 2
        Do(g, TkActionType.TakeRoad, 0);
        Assert.Equal(TkPhase.Moving, g.Phase);
        g.LandOn(1, 3);
        Assert.Equal((TkPhase.Choose, 2), (g.Phase, g.Offer.Count));
    }

    [Fact]
    public void SunQuanCantRollAgainInTheAgeOfWar()
    {
        foreach (var (rounds, round, again) in new[] { (0, 30, true), (0, 31, false), (30, 30, true) })
        {
            var g = New(2, true, rounds, TkLord.SunQuan, TkLord.LiuBei);
            g.Round = round;
            Do(g, TkActionType.Roll);
            Assert.Equal(again, g.Phase == TkPhase.Reroll);
        }
    }

    [Fact]
    public void MoneyIsShownInThreeCoins()
    {
        Assert.Equal((2, 3, 5), TkText.Split(235));
        Assert.Equal((0, 0, 5), TkText.Split(5));
    }

    // ---- Deals between lords ----

    static bool Offer(TkGame g, int to, int[] gives, int[] gets, int pays = 0) =>
        g.Apply(g.Actor, new TkAction(TkActionType.OfferTrade, Trade: new TkTrade(g.Actor, to, gives, gets, pays)));

    [Fact]
    public void ADealSwapsPlacesAndMoney_AndTheTurnGoesOn()
    {
        var g = New();
        g.Give(Yongchang, 0, 1);
        g.PutUp(Yongchang, TkBuilding.Market);
        g.Give(Jiange, 1, 0, mortgaged: true);
        int mine = g.Players[0].Money, theirs = g.Players[1].Money;
        Assert.True(Offer(g, 1, [Yongchang], [Jiange], 120));
        Assert.Equal((TkPhase.Trade, 1, 0), (g.Phase, g.Actor, g.Current));
        Assert.False(g.Apply(0, new TkAction(TkActionType.Roll)));
        Assert.False(g.Apply(0, new TkAction(TkActionType.AcceptTrade)));
        Assert.False(g.Apply(1, new TkAction(TkActionType.Roll)));
        Assert.True(Do(g, TkActionType.AcceptTrade));
        Assert.Equal((TkPhase.Roll, 0), (g.Phase, g.Actor));
        Assert.Equal((1, 0), (g.OwnerOf(Yongchang), g.OwnerOf(Jiange)));
        Assert.Equal((1, TkBuilding.Market, true), (g.StageOf(Yongchang), g.BuildingOf(Yongchang), g.IsMortgaged(Jiange)));
        Assert.Equal((mine - 120, theirs + 120), (g.Players[0].Money, g.Players[1].Money));
        // The other way round, the rival pays; a no changes nothing; and two offers are all for one turn.
        Assert.True(Offer(g, 1, [Jiange], [], -50));
        Assert.True(Do(g, TkActionType.RefuseTrade));
        Assert.Equal((0, mine - 120), (g.OwnerOf(Jiange), g.Players[0].Money));
        Assert.False(Offer(g, 1, [Jiange], [], -50));
        Assert.True(Do(g, TkActionType.Roll));
    }

    [Fact]
    public void DealsThatAreNotAllowed()
    {
        var g = New();
        g.Give(Yongchang, 0);
        g.Give(Jianning, 1);
        g.Give(Chengdu, 1, 3);
        Assert.False(Offer(g, 1, [], [], 100));                         // nothing changes hands
        Assert.False(Offer(g, 1, [Yongchang], []));                     // a gift
        Assert.False(Offer(g, 1, [Yongchang], [], 10));                 // a gift with money on top
        Assert.False(Offer(g, 1, [], [Jianning], -10));
        Assert.False(Offer(g, 1, [Jianning], [Yongchang]));             // not theirs to give
        Assert.False(Offer(g, 1, [Yongchang, Yongchang], [Jianning]));
        Assert.False(Offer(g, 1, [], [Chengdu], 500));                  // a governor's hall
        Assert.False(Offer(g, 1, [], [Jianning], 1501));                // more than I have
        Assert.False(Offer(g, 1, [Yongchang], [], -1501));
        Assert.False(Offer(g, 1, [Yongchang], [], int.MinValue));
        Assert.False(Offer(g, 0, [Yongchang], [Yongchang]));
        Assert.False(Offer(g, 3, [Yongchang], [Jianning]));
        Assert.False(Offer(g, -1, [Yongchang], [Jianning]));
        Assert.False(Offer(g, 1, [-1], [99], 5));
        Assert.False(g.Apply(0, new TkAction(TkActionType.OfferTrade)));
        Assert.False(g.Apply(0, new TkAction(TkActionType.OfferTrade, Trade: new TkTrade(1, 0, [Jianning], [Yongchang], 0))));
        Assert.Equal(TkPhase.Roll, g.Phase);
        var whole = new TkTrade(0, 1, [Yongchang], [Jianning], 0);
        Assert.Empty(whole.NewProvinces(g.OwnerOf));
        Assert.Equal([(0, TkProvince.Nanzhong)], new TkTrade(0, 1, [], [Jianning], 100).NewProvinces(g.OwnerOf));
    }

    [Theory]
    [InlineData(0)] [InlineData(1)] [InlineData(2)]
    public void ResigningWhileADealIsOpen(int seat)
    {
        var g = New();
        g.Give(Yongchang, 0);
        g.Give(Jianning, 1);
        Assert.True(Offer(g, 1, [Yongchang], [Jianning]));
        Assert.True(g.Resign(seat));
        Assert.Equal(seat switch { 0 => (TkPhase.Roll, 1), 1 => (TkPhase.Roll, 0), _ => (TkPhase.Trade, 1) }, (g.Phase, g.Actor));
        Assert.Equal(seat == 2, g.OpenTrade is not null);
        if (seat == 2) Assert.True(Do(g, TkActionType.AcceptTrade));
        Assert.True(Do(g, TkActionType.Roll));
    }

    [Theory]
    [InlineData(TkLevel.Beginner)] [InlineData(TkLevel.Medium)] [InlineData(TkLevel.Difficult)]
    public void ComputerLordsKnowAGoodDeal(TkLevel level)
    {
        var g = New();
        g.Give(Yongchang, 0);
        g.Give(Jianning, 1);
        g.Give(Chengdu, 1);
        TkMood Says(int[] gives, int[] gets, int pays) => TkBot.Judge(g, 1, new TkTrade(0, 1, gives, gets, pays), level);
        Assert.Equal(TkMood.No, Says([], [Chengdu], 100));
        Assert.Equal(TkMood.Yes, Says([], [Chengdu], 1400));
        Assert.Equal(TkMood.No, Says([Yongchang], [Chengdu], 0));
        Assert.Equal(TkMood.No, Says([Yongchang], [], -1490)); // it would be left without money
        // The better the price, the better the mood.
        var moods = Enumerable.Range(0, 60).Select(i => Says([], [Jianning], i * 20)).ToList();
        Assert.Equal(moods.Order(), moods);
        Assert.Equal(TkMood.Yes, moods[^1]);
    }

    [Fact]
    public void ComputerLordsOfferDeals_ButNotAgainAtOnceAfterANo()
    {
        var g = New(2);
        g.Round = 5;
        // Each has the city the other needs.
        g.Give(Yongchang, 0); g.Give(Jianning, 1);
        g.Give(26, 1); g.Give(27, 1); g.Give(29, 0);
        g.Give(4, 0); g.Give(5, 0); g.Give(6, 1);
        var a = TkBot.Decide(g, 0, TkLevel.Medium, new Random(1));
        Assert.Equal(TkActionType.OfferTrade, a.Type);
        Assert.NotEqual(TkActionType.OfferTrade, TkBot.Decide(g, 0, TkLevel.Medium, new Random(1), mayTrade: false).Type);
        Assert.True(g.Apply(0, a));
        Assert.Equal(TkActionType.AcceptTrade, TkBot.Decide(g, 1, TkLevel.Medium, new Random(1)).Type);
        Assert.Equal(TkActionType.RefuseTrade, TkBot.Decide(g, 1, TkLevel.Medium, new Random(1), mayTrade: false).Type);
        Assert.True(Do(g, TkActionType.RefuseTrade));
        Assert.NotEqual(TkActionType.OfferTrade, TkBot.Decide(g, 0, TkLevel.Medium, new Random(1)).Type);
        g.Round += TkBot.OfferEvery;
        Assert.False(TkBot.Decide(g, 0, TkLevel.Medium, new Random(1)) is { Type: TkActionType.OfferTrade } again && again.Trade!.Gets.Intersect(a.Trade!.Gets).Any());
    }

    [Fact]
    public void ALordOnTheRoad_RidesOnWhenSomeoneElseGivesUp()
    {
        using var room = new TkRoom("TEST9", new TkRoomSettings { Players = 3, Rounds = 30 }, new Random(3));
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        string[] ids = ["a", "b", "c"];
        foreach (string id in ids) room.Connect(id, id);
        Assert.True(room.Start("a"));
        var g = room.Game!;
        int me = g.Actor;
        g.NextRoll(3, 4);
        Assert.True(room.Act(ids[me], new TkAction(TkActionType.TakeRoad, 0))); // past the fork at Chang'an
        void Wait(int ms) { for (int i = 0; i < ms; i += 200) { now = now.AddMilliseconds(200); room.TickNow(); } }
        for (int i = 0; i < 40 && room.GetView("a").RidingFrom < 0; i++) Wait(200);
        Wait(1200);
        var before = room.GetView("a");
        Assert.Equal(TkPhase.Moving, before.Phase);
        Assert.NotEqual(g.Players[me].Position, before.RidingFrom); // past the first space
        Assert.True(room.Resign(ids[(me + 1) % 3]));
        room.TickNow();
        var after = room.GetView("a");
        Assert.Equal((before.RidingFrom, before.Seats[me].Position), (after.RidingFrom, after.Seats[me].Position));
        Wait(600);
        Assert.Equal(before.Seats[me].Position, room.GetView("a").RidingFrom);
    }

    [Fact]
    public void ADealWaits45Seconds_AndIsNeverAcceptedForAPlayer()
    {
        using var room = new TkRoom("TEST7", new TkRoomSettings { Players = 2, Rounds = 30 }, new Random(3));
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        room.Connect("a", "A");
        room.Connect("b", "B");
        Assert.True(room.Start("a"));
        var g = room.Game!;
        int me = g.Actor, other = 1 - me;
        string[] ids = ["a", "b"];
        g.Give(Yongchang, me);
        g.Give(Chengdu, other);
        var gift = new TkTrade(me, other, [Yongchang], [], -5); // nearly free: a computer lord would take it
        Assert.True(room.GetView(ids[me]).CanTrade);
        Assert.False(room.GetView(ids[other]).CanTrade);
        Assert.Null(room.Judge(ids[me], gift)); // people speak for themselves
        Assert.True(room.Act(ids[me], new TkAction(TkActionType.OfferTrade, Trade: gift)));
        var view = room.GetView(ids[other]);
        Assert.True(view.MyMove);
        Assert.Equal(45, view.SecondsLeft!.Value, 1);
        Assert.NotNull(room.GetView("a stranger").OpenTrade);
        now = now.AddSeconds(44);
        room.TickNow();
        Assert.Equal(TkPhase.Trade, g.Phase);
        now = now.AddSeconds(2);
        room.TickNow();
        Assert.Equal((TkPhase.Roll, me, me), (g.Phase, g.Actor, g.OwnerOf(Yongchang)));
        Assert.Null(room.GetView(ids[me]).SecondsLeft); // no turn timer in this room
    }

    [Fact]
    public void HomeCities_OneForEachLord_WithMoneyToMakeItFair()
    {
        var lords = Enum.GetValues<TkLord>();
        Assert.Equal(lords.Length, lords.Select(l => TkBoard.HomeOf(l).City).Distinct().Count());
        Assert.All(lords, l => Assert.True(TkBoard.Spaces[TkBoard.HomeOf(l).City].IsCity && TkBoard.HomeOf(l).Money >= 0));
        var plain = new TkGame(new TkSettings { Powers = false, Lords = [TkLord.CaoCao, TkLord.SunQuan] }, new Random(1));
        var g = new TkGame(new TkSettings { Powers = false, HomeCities = true, Lords = [TkLord.CaoCao, TkLord.SunQuan] }, new Random(1));
        Assert.Empty(plain.Owned(0).Concat(plain.Owned(1)));
        for (int s = 0; s < 2; s++)
        {
            var (city, money) = TkBoard.HomeOf(g.Players[s].Lord);
            Assert.Equal([city], g.Owned(s));
            Assert.Equal(0, g.StageOf(city));
            Assert.Equal(plain.Players[s].Money + money, g.Players[s].Money);
        }
        Assert.Equal(g.FromCourt - g.ToCourt, g.Players.Sum(p => (long)p.Money));

        using var room = new TkRoom("TEST8", new TkRoomSettings { QuickPlay = true, HomeCities = true, Lord = TkLord.LuBu }, new Random(2));
        room.Connect("me", "Me");
        Assert.Equal(0, room.GetView("me").Board[TkBoard.HomeOf(TkLord.LuBu).City].Owner);
    }

    [Theory]
    [InlineData(2000, 2000)] [InlineData(4000, 4000)] [InlineData(1500, 2000)] [InlineData(999999, 2000)]
    public void TheHostChoosesTheStartingMoney_TheSameForEveryLord(int chosen, int money)
    {
        using var room = new TkRoom("TEST9", new TkRoomSettings { QuickPlay = true, Powers = false, StartMoney = chosen }, new Random(4));
        room.Connect("me", "Me");
        var g = room.Game!;
        // Each later lord has a little more, because going first is worth something.
        // The first has just been paid, too.
        Assert.Equal([g.SalaryOf(g.FirstSeat), 40, 80, 120], Enumerable.Range(0, 4).Select(i => g.Players[(g.FirstSeat + i) % 4].Money - money));
    }

    [Theory]
    [InlineData(30, 4)] [InlineData(20, 2)] [InlineData(0, 3)]
    public void TheLookBackMatchesTheGame(int rounds, int players)
    {
        for (int seed = 0; seed < 20; seed++)
        {
            var rng = new Random(seed);
            var g = new TkGame(new TkSettings { Rounds = rounds, HomeCities = seed % 2 == 0, Lords = Enum.GetValues<TkLord>().Take(players).ToArray() }, rng);
            while (g.Phase != TkPhase.GameOver)
                if (!g.Advance()) Assert.True(g.Apply(g.Actor, TkBot.Decide(g, g.Actor, TkLevel.Medium, rng)));
            var look = TkSummary.Of(g);
            // One line for the start of every round, and one for the end.
            Assert.Equal(Enumerable.Range(1, g.Round).Append(g.Round), look.Months.Select(m => m.Round));
            Assert.Equal(Enumerable.Range(0, players).Select(g.WealthOf), look.Months[^1].Wealth);
            Assert.Contains(g.Winners[0], Enumerable.Range(0, players).Where(s => look.Months[^1].Wealth[s] == look.Months[^1].Wealth.Max()));
            Assert.Equal(look.Awards.Count, look.Awards.Select(a => a.Kind).Distinct().Count());
            // Two lucky lords can get through a short game without a single toll.
            if (!g.Log.Any(e => e.Kind == TkLogKind.Toll)) { Assert.DoesNotContain(look.Awards, a => a.Kind <= TkAwardKind.BiggestToll); continue; }
            var tolls = look.Awards.Single(a => a.Kind == TkAwardKind.Tolls);
            Assert.Equal(Enumerable.Range(0, players).Max(s => g.Log.Where(e => e.Kind == TkLogKind.Toll && e.A == s).Sum(e => e.C)), tolls.Amount);
            var big = look.Awards.Single(a => a.Kind == TkAwardKind.BiggestToll);
            Assert.NotEqual(big.Seat, big.Other);
            Assert.True(TkBoard.Spaces[look.Awards.Single(a => a.Kind == TkAwardKind.BestCity).Space].CanOwn);
        }
    }

    [Theory]
    [InlineData(TkLevel.Beginner, 30, 4)] [InlineData(TkLevel.Medium, 0, 4)] [InlineData(TkLevel.Difficult, 0, 3)] [InlineData(TkLevel.Difficult, 20, 2)]
    public void WholeGamesEnd_WithEveryMoveLegalAndNoMoneyLost(TkLevel level, int rounds, int players)
    {
        for (int seed = 0; seed < 150; seed++)
        {
            var rng = new Random(seed);
            var g = new TkGame(new TkSettings { Rounds = rounds, Lords = Enum.GetValues<TkLord>().OrderBy(_ => rng.Next()).Take(players).ToArray() }, rng);
            for (int n = 0; g.Phase != TkPhase.GameOver; n++)
            {
                Assert.True(n < 20000);
                if (!g.Advance())
                {
                    var a = TkBot.Decide(g, g.Actor, level, rng);
                    Assert.True(g.Apply(g.Actor, a), $"seed {seed}: {a} in {g.Phase}");
                }
                Assert.Equal(g.FromCourt - g.ToCourt, g.Players.Sum(p => (long)p.Money));
                Assert.All(g.Players, p => Assert.True(p.Money >= 0));
            }
            Assert.NotEmpty(g.Winners);
        }
    }

    [Fact]
    public void ARoomPlaysAWholeGame_SavesItOnce_AndKeepsHandsSecret()
    {
        var room = new TkRoom("TEST1", new TkRoomSettings { QuickPlay = true, Rounds = 20, Lord = TkLord.LiuBei, TurnSeconds = 30 }, new Random(5));
        var saved = new List<FinishedGame>();
        room.Archive = new Recorder(saved);
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        room.Connect("me", "Me");
        Assert.Equal(TkLord.LiuBei, room.GetView("me").Me!.Lord);
        for (int i = 0; i < 20000 && !room.IsFinished; i++)
        {
            now = now.AddSeconds(5); // my own clock runs out too, so the room plays for me
            room.TickNow();
        }
        var view = room.GetView("me");
        Assert.Equal(TkPhase.GameOver, view.Phase);
        room.TickNow();
        Assert.Equal(21, view.Summary!.Months.Count);
        Assert.Single(saved);
        Assert.Equal(GameType.ThreeKingdoms, saved[0].Type);
        Assert.Empty(room.GetView("someone else").Hand);
        Assert.True(room.PlayAgain("me"));
        Assert.Null(room.GetView("me").Summary);
        Assert.Equal(TkLord.LiuBei, room.GetView("me").Me!.Lord);
        room.Dispose();
    }

    [Fact]
    public void FastRoomsAreFaster_AndOnlyTheHostSetsTheSpeed()
    {
        double normal = SecondsForTenRounds(false), fast = SecondsForTenRounds(true);
        Assert.InRange(fast / normal, 0.3, 0.7);

        using var room = new TkRoom("TEST5", new TkRoomSettings());
        room.Connect("host", "A");
        room.Connect("guest", "B");
        Assert.False(room.SetFast("guest", true));
        Assert.True(room.SetFast("host", true));
        Assert.True(room.GetView("guest").Settings.Fast);

        static double SecondsForTenRounds(bool fast)
        {
            using var room = new TkRoom("TEST4", new TkRoomSettings { QuickPlay = true, Players = 4, Fast = fast, TurnSeconds = 1 }, new Random(8));
            var start = DateTime.UtcNow;
            var now = start;
            room.Clock = () => now;
            room.Connect("me", "Me");
            while (room.Game!.Round <= 10 && !room.IsFinished) { now = now.AddMilliseconds(200); room.TickNow(); }
            return (now - start).TotalSeconds;
        }
    }

    [Fact]
    public void SoundsGoWithWhatHappens()
    {
        using var room = new TkRoom("TEST6", new TkRoomSettings { QuickPlay = true, Rounds = 20, TurnSeconds = 1 }, new Random(4));
        var now = DateTime.UtcNow;
        room.Clock = () => now;
        room.Connect("me", "Me");
        var last = room.GetView("me");
        Assert.Empty(TkSounds.Between(null, last));
        Assert.Empty(TkSounds.Between(last, last));
        var heard = new Dictionary<string, int>();
        for (int i = 0; i < 60000 && !room.IsFinished; i++)
        {
            now = now.AddMilliseconds(200);
            room.TickNow();
            var view = room.GetView("me");
            var sounds = TkSounds.Between(last, view);
            Assert.InRange(sounds.Count, 0, 3);
            foreach (string s in sounds) heard[s] = heard.GetValueOrDefault(s) + 1;
            last = view;
        }
        Assert.True(room.IsFinished);
        Assert.All(heard.Keys, s => Assert.Contains(s, TkSounds.Names));
        Assert.All(new[] { "dice", "hooves", "gong", "build", "coins", "card", "turn" }, s => Assert.True(heard.GetValueOrDefault(s) > 0, s));
        Assert.Equal(1, heard.GetValueOrDefault("win") + heard.GetValueOrDefault("lose"));
        Assert.True(heard["hooves"] > heard["dice"]);
    }

    [Fact]
    public void TwoPlayersCantTakeTheSameLord()
    {
        using var room = new TkRoom("TEST2", new TkRoomSettings());
        room.Connect("a", "A");
        room.Connect("b", "B");
        Assert.True(room.ChooseLord("a", TkLord.CaoCao));
        Assert.False(room.ChooseLord("b", TkLord.CaoCao));
        Assert.True(room.ChooseLord("a", null));
        Assert.True(room.ChooseLord("b", TkLord.CaoCao));
        Assert.True(room.Start("a"));
        Assert.Equal(4, room.GetView("a").Seats.Select(s => s.Lord).Distinct().Count());
        Assert.Equal(TkLord.CaoCao, room.GetView("b").Me!.Lord);
    }

    sealed class Recorder(List<FinishedGame> saved) : IGameArchive
    {
        public void Save(FinishedGame game) => saved.Add(game);
    }
}
