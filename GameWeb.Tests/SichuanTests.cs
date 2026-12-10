using GameWeb.Games.Mahjong;
using GameWeb.Games.Sichuan;

namespace GameWeb.Tests;

public class SichuanScoringTests
{
    static int[] C(string s) => Tiles.ToCounts(Tiles.Parse(s));
    static int T(string s) => Tiles.Parse(s)[0];

    static ScScore? Score(string concealed, int missing = 2, Meld[]? melds = null, bool selfDrawn = false, int maxFan = 4) =>
        ScScoring.Evaluate(new ScWinContext
        {
            Concealed = C(concealed), Melds = melds ?? [], MissingSuit = missing, SelfDrawn = selfDrawn, MaxFan = maxFan,
        });

    [Fact]
    public void BasicWin_IsZeroFan_OnePoint()
    {
        var s = Score("123m456m789m234p55p")!;
        Assert.Equal(0, s.Fan);
        Assert.Equal(1, s.Points);
        Assert.Contains(ScScoring.F.Basic, s.Items);
    }

    [Fact]
    public void HoldingTheMissingSuit_IsNotAWin()
    {
        Assert.Null(Score("123m456m789m234p55s", missing: 2));
        Assert.NotNull(Score("123m456m789m234s55s", missing: 1));
    }

    [Fact]
    public void SevenPairs_TwoFan()
    {
        var s = Score("11223344m556677p")!;
        Assert.Contains(ScScoring.F.SevenPairs, s.Items);
        Assert.Equal(2, s.Fan);
    }

    [Fact]
    public void SevenPairs_WithFourAlike_AddsARoot()
    {
        var s = Score("11112233m445566p")!;
        Assert.Equal(3, s.Fan);
        Assert.Contains(ScScoring.F.Gen, s.Items);
    }

    [Fact]
    public void PureOneSuitAllPungs_ThreeFan()
    {
        var s = Score("111333555777m99m")!;
        Assert.Contains(ScScoring.F.AllPungs, s.Items);
        Assert.Contains(ScScoring.F.PureSuit, s.Items);
        Assert.Equal(3, s.Fan);
        Assert.Equal(8, s.Points);
    }

    [Fact]
    public void TerminalInEverySet_TwoFan()
    {
        var s = Score("123m789m123p789p99p")!;
        Assert.Contains(ScScoring.F.Terminals, s.Items);
        Assert.Equal(2, s.Fan);
    }

    [Fact]
    public void GoldenHook_FourMeldsAndAPair()
    {
        Meld[] melds =
        [
            new(MeldType.Pung, T("2m"), false), new(MeldType.Pung, T("4m"), false),
            new(MeldType.Pung, T("6p"), false), new(MeldType.Pung, T("8p"), false),
        ];
        var s = Score("55m", melds: melds)!;
        Assert.Contains(ScScoring.F.SingleWait, s.Items);
        Assert.Contains(ScScoring.F.AllPungs, s.Items);
        Assert.Equal(2, s.Fan);
    }

    [Fact]
    public void Fan_StopsAtTheCap()
    {
        // Pure suit (2) + seven pairs (2) + root (1) + self-drawn (1) = 6, capped at 4.
        var s = Score("11112233445566m", selfDrawn: true, maxFan: 4)!;
        Assert.Equal(4, s.Fan);
        Assert.True(s.Capped);
        Assert.Equal(16, s.Points);
    }

    [Fact]
    public void BestWaitingScore_FindsTheBestWait()
    {
        var s = ScScoring.BestWaitingScore(C("123p456p789p11m23m"), [], missingSuit: 2, maxFan: 4);
        Assert.NotNull(s);
        Assert.Null(ScScoring.BestWaitingScore(C("13579m13579p246m"), [], missingSuit: 2, maxFan: 4));
    }
}

public class SichuanGameTests
{
    static List<int> P(string s) => Tiles.Parse(s);
    static int T(string s) => Tiles.Parse(s)[0];

    static List<int> FillerWall(int n) => Enumerable.Range(0, n).Select(i => T("5p")).ToList();

    static ScGame Start(string[] hands, List<int> wall, int[] missing, int maxFan = 4)
    {
        var g = new ScGame(new ScSettings { MaxFan = maxFan, Hands = 4 });
        g.StartWithTiles(hands.Select(P).ToArray(), wall, missing);
        return g;
    }

    [Fact]
    public void Deal_StartsWithEveryoneChoosingAMissingSuit()
    {
        var g = new ScGame(new ScSettings(), new Random(1));
        g.StartMatch();
        Assert.Equal(ScPhase.ChooseMissing, g.Phase);
        Assert.All(g.Players, p => Assert.Equal(13, p.Hand.Count));
        Assert.All(g.Players.SelectMany(p => p.Hand), t => Assert.True(t < 27));
        Assert.Equal(108 - 52, g.WallCount);
        for (int s = 0; s < 4; s++) Assert.True(g.Apply(s, new ScAction(ScActionType.ChooseMissing, s % 3)));
        Assert.Equal(ScPhase.Turn, g.Phase);
        Assert.Equal(14, g.Players[0].Hand.Count);
        Assert.False(g.Apply(1, new ScAction(ScActionType.ChooseMissing, 0)));
    }

    [Fact]
    public void MissingSuit_MustBeDiscardedFirst()
    {
        var g = Start(["123m456m789m123p9s", "111p222p333p444p5p", "123m456m789m11s22s", "111p222p333p444p6p"],
            [T("4p"), .. FillerWall(20)], [2, 0, 1, 0]);
        var opts = g.GetTurnOptions(0)!;
        Assert.True(opts.MustDiscardMissing);
        Assert.Equal([T("9s")], opts.Discardable);
        Assert.False(g.Apply(0, new ScAction(ScActionType.Discard, T("1m"))));
        Assert.True(g.Apply(0, new ScAction(ScActionType.Discard, T("9s"))));
    }

    [Fact]
    public void DiscardWin_DoesNotEndTheHand()
    {
        var g = Start(["123m456m789m123p9s", "123p456p789p55s99s", "123m456m789m11s22s", "111p222p333p444p6p"],
            [T("4p"), T("7p"), .. FillerWall(20)], [2, 0, 1, 0]);
        Assert.True(g.Apply(0, new ScAction(ScActionType.Discard, T("9s"))));
        Assert.Equal(ScPhase.Claim, g.Phase);
        Assert.True(g.GetClaimOptions(1)!.Win);
        Assert.True(g.Apply(1, new ScAction(ScActionType.Win)));

        Assert.Equal(1, g.Players[1].WinOrder);
        Assert.Equal(-1, g.Players[0].Score);
        Assert.Equal(1, g.Players[1].Score);
        Assert.Equal(ScPhase.Turn, g.Phase);
        Assert.Equal(2, g.CurrentSeat);   // play goes on from the seat after the winner
        Assert.Equal(3, g.ActiveCount);
    }

    [Fact]
    public void OneDiscard_CanPaySeveralWinners_AndEndsTheHandWhenOneIsLeft()
    {
        var g = Start(["123m456m789m123p9s", "123p456p789p55s99s", "123m456m789m11s99s", "123m456m789m33s99s"],
            [T("4p"), .. FillerWall(20)], [2, 0, 1, 1]);
        Assert.True(g.Apply(0, new ScAction(ScActionType.Discard, T("9s"))));
        Assert.True(g.Apply(1, new ScAction(ScActionType.Win)));
        Assert.True(g.Apply(2, new ScAction(ScActionType.Win)));
        Assert.True(g.Apply(3, new ScAction(ScActionType.Win)));

        Assert.Equal(ScPhase.HandOver, g.Phase);
        Assert.Equal(3, g.LastResult!.Wins.Count);
        Assert.Equal(-3, g.LastResult.Delta[0]);
        Assert.False(g.LastResult.WallEmptied);
    }

    [Fact]
    public void ConcealedKong_IsPaidByEveryOtherPlayer()
    {
        var g = Start(["1111m234m567m888m", "111p222p333p444p5p", "123m456m789m11s22s", "111p222p333p444p6p"],
            [T("9m"), .. FillerWall(20)], [2, 0, 1, 0]);
        var opts = g.GetTurnOptions(0)!;
        Assert.Contains(T("1m"), opts.ConcealedKongs);
        Assert.True(g.Apply(0, new ScAction(ScActionType.ConcealedKong, T("1m"))));
        Assert.Equal(6, g.Players[0].Score);
        Assert.All(new[] { 1, 2, 3 }, s => Assert.Equal(-2, g.Players[s].Score));
        Assert.Equal(ScPhase.Turn, g.Phase);
        Assert.Equal(0, g.CurrentSeat);
    }

    [Fact]
    public void PassingAWin_BlocksWinningOnDiscardsUntilYourNextTurn()
    {
        // Seat 2 waits on 1s or 4s, passes the 1s, and so cannot win on seat 1's 4s either.
        var g = Start(["123m456m789m123p1s", "111p222p333p444p4s", "123m456m789m23s55s", "555p666p777p888p2p"],
            [T("4p"), T("5p"), .. FillerWall(20)], [2, 0, 1, 0]);
        Assert.True(g.Apply(0, new ScAction(ScActionType.Discard, T("1s"))));
        Assert.True(g.GetClaimOptions(2)!.Win);
        Assert.True(g.Apply(2, new ScAction(ScActionType.Pass)));
        Assert.True(g.Players[2].PassedWin);

        Assert.Equal(1, g.CurrentSeat);
        Assert.True(g.Apply(1, new ScAction(ScActionType.Discard, T("4s"))));
        Assert.Equal(ScPhase.Turn, g.Phase);   // no claim window: seat 2 may not win yet
        Assert.Equal(2, g.CurrentSeat);
        Assert.False(g.Players[2].PassedWin);   // cleared on their own draw
    }

    [Fact]
    public void DrawnHand_FlowerPigAndNotReadyPlayersPay()
    {
        var g = Start(["123m456m789m123p9s", "123p456p789p11m23m", "13579m13579p246m", "111m222m333m444m5m"],
            [T("9s")], [2, 2, 2, 2]);
        Assert.True(g.Apply(0, new ScAction(ScActionType.Discard, T("9s"))));

        Assert.Equal(ScPhase.HandOver, g.Phase);
        var r = g.LastResult!;
        Assert.True(r.WallEmptied);
        int cap = ScScoring.Points(4);
        int seat3Wait = ScScoring.BestWaitingScore(Tiles.ToCounts(P("111m222m333m444m5m")), [], 2, 4)!.Points;
        Assert.Equal(-3 * cap, r.Delta[0]);                       // still holding bamboo: pays everyone the cap
        Assert.Equal(cap - 1 - seat3Wait, r.Delta[2]);            // not ready: pays each ready player
        Assert.Equal(0, r.Delta.Sum());
    }

    [Theory]
    [InlineData(1)]
    [InlineData(7)]
    [InlineData(42)]
    public void Bots_PlayAWholeMatch(int seed)
    {
        var g = new ScGame(new ScSettings { Hands = 4, MaxFan = 4 }, new Random(seed));
        g.StartMatch();
        for (int step = 0; step < 20000 && g.Phase != ScPhase.MatchOver; step++)
        {
            IEnumerable<int> seats = g.Phase switch
            {
                ScPhase.ChooseMissing => Enumerable.Range(0, 4).Where(s => g.Players[s].Missing < 0),
                ScPhase.Turn => new[] { g.CurrentSeat },
                ScPhase.Claim or ScPhase.RobKong => g.PendingClaimSeats().ToList(),
                _ => Enumerable.Range(0, 4).Where(s => !g.Ready[s]),
            };
            int seat = seats.First();
            Assert.True(g.Apply(seat, ScBot.Decide(g, seat)), $"Bot move refused in {g.Phase} for seat {seat}");
        }
        Assert.Equal(ScPhase.MatchOver, g.Phase);
        Assert.Equal(0, g.Players.Sum(p => p.Score));
    }
}
