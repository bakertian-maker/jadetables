using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Taiwanese;

/// <summary>A scoring pattern with its Taiwanese name in both scripts.</summary>
public sealed record TwItem(string Name, string Hant, string Hans, int Tai);

public sealed record TwScore(IReadOnlyList<TwItem> Items, int Total);

/// <summary>Wins in the first go-round, before any claim or kong.</summary>
public enum TwBlessing
{
    None,
    /// <summary>The dealer wins with the tiles dealt.</summary>
    Heaven,
    /// <summary>Another player wins with their first draw.</summary>
    Earth,
    /// <summary>Another player wins on a discard before their first turn.</summary>
    Man,
}

public sealed class TwWinContext
{
    /// <summary>Concealed tile counts including the winning tile.</summary>
    public required int[] Concealed { get; init; }
    public required IReadOnlyList<Meld> Melds { get; init; }
    public IReadOnlyList<int> Flowers { get; init; } = [];
    public required int WinTile { get; init; }
    public bool SelfDrawn { get; init; }
    public int SeatWind { get; init; }
    public int PrevailingWind { get; init; }
    public bool LastTile { get; init; }
    public bool Replacement { get; init; }
    public bool RobbingKong { get; init; }
    public TwBlessing Blessing { get; init; }
}

/// <summary>
/// Taiwanese tai (台) scoring. Tables differ from home to home; this is the common set, without the
/// optional ready declaration. The dealer's extra tai depend on who pays, so the game adds them.
/// </summary>
public static class TwScoring
{
    public static class T
    {
        public static readonly TwItem SelfDrawn = new("Self-drawn", "自摸", "自摸", 1);
        public static readonly TwItem Concealed = new("Concealed hand", "門清", "门清", 1);
        public static readonly TwItem Dragon = new("Dragon pung", "三元牌", "三元牌", 1);
        public static readonly TwItem SeatWind = new("Seat wind pung", "門風", "门风", 1);
        public static readonly TwItem RoundWind = new("Prevailing wind pung", "圈風", "圈风", 1);
        public static readonly TwItem SeatFlower = new("Your own flower", "正花", "正花", 1);
        public static readonly TwItem SingleWait = new("Only one winning tile", "獨聽", "独听", 1);
        public static readonly TwItem Replacement = new("Win on a replacement tile", "槓上開花", "杠上开花", 1);
        public static readonly TwItem RobbingKong = new("Robbing a kong", "搶槓", "抢杠", 1);
        public static readonly TwItem LastDraw = new("Win on the last tile", "海底撈月", "海底捞月", 1);
        public static readonly TwItem LastDiscard = new("Win on the last discard", "河底撈魚", "河底捞鱼", 1);
        public static readonly TwItem HalfMelded = new("All sets claimed, self-drawn", "半求人", "半求人", 1);
        public static readonly TwItem AllChows = new("All chows", "平胡", "平胡", 2);
        public static readonly TwItem AllMelded = new("All sets claimed, won on a discard", "全求人", "全求人", 2);
        public static readonly TwItem ThreeConcealed = new("Three concealed pungs", "三暗刻", "三暗刻", 2);
        public static readonly TwItem FlowerSet = new("Four seasons or four plants", "花槓", "花杠", 2);
        public static readonly TwItem ConcealedSelfDrawn = new("Concealed and self-drawn", "門清自摸", "门清自摸", 3);
        public static readonly TwItem AllPungs = new("All pungs", "碰碰胡", "碰碰胡", 4);
        public static readonly TwItem MixedSuit = new("Mixed one suit", "混一色", "混一色", 4);
        public static readonly TwItem SmallDragons = new("Small three dragons", "小三元", "小三元", 4);
        public static readonly TwItem FourConcealed = new("Four concealed pungs", "四暗刻", "四暗刻", 5);
        public static readonly TwItem FiveConcealed = new("Five concealed pungs", "五暗刻", "五暗刻", 8);
        public static readonly TwItem PureSuit = new("Pure one suit", "清一色", "清一色", 8);
        public static readonly TwItem BigDragons = new("Great three dragons", "大三元", "大三元", 8);
        public static readonly TwItem SmallWinds = new("Small four winds", "小四喜", "小四喜", 8);
        public static readonly TwItem SevenFlowers = new("Seven flowers take the eighth", "七搶一", "七抢一", 8);
        public static readonly TwItem EightFlowers = new("All eight flowers", "八仙過海", "八仙过海", 8);
        public static readonly TwItem Man = new("Blessing of man", "人胡", "人胡", 8);
        public static readonly TwItem Earth = new("Blessing of earth", "地胡", "地胡", 16);
        public static readonly TwItem BigWinds = new("Great four winds", "大四喜", "大四喜", 16);
        public static readonly TwItem AllHonours = new("All honours", "字一色", "字一色", 16);
        public static readonly TwItem Heaven = new("Blessing of heaven", "天胡", "天胡", 24);
    }

    /// <summary>Every scoring pattern, in the order shown on the rules page.</summary>
    public static readonly TwItem[] AllPatterns =
    [
        T.SelfDrawn, T.Concealed, T.Dragon, T.SeatWind, T.RoundWind, T.SeatFlower, T.SingleWait, T.Replacement,
        T.RobbingKong, T.LastDraw, T.LastDiscard, T.HalfMelded,
        T.AllChows, T.AllMelded, T.ThreeConcealed, T.FlowerSet, T.ConcealedSelfDrawn,
        T.AllPungs, T.MixedSuit, T.SmallDragons, T.FourConcealed,
        T.FiveConcealed, T.PureSuit, T.BigDragons, T.SmallWinds, T.SevenFlowers, T.EightFlowers, T.Man,
        T.Earth, T.BigWinds, T.AllHonours, T.Heaven,
    ];

    /// <summary>Scores a complete hand the best way it can be read; null if it isn't a winning hand.</summary>
    public static TwScore? Evaluate(TwWinContext ctx)
    {
        var readings = HandAnalyzer.Decompose(ctx.Concealed);
        if (readings.Count == 0) return null;
        bool single = Waits(ctx) == 1;
        return readings.Select(d => Score(ctx, d, single)).MaxBy(s => s.Total);
    }

    /// <summary>How many kinds of tile would have completed the hand (kinds the player already holds all of don't count).</summary>
    static int Waits(TwWinContext ctx)
    {
        var c = (int[])ctx.Concealed.Clone();
        c[ctx.WinTile]--;
        int waits = 0;
        for (int k = 0; k < Tiles.KindCount; k++)
        {
            int held = c[k] + ctx.Melds.Sum(m => m.TilesInMeld.Count(t => t == k));
            if (held >= 4) continue;
            c[k]++;
            if (HandAnalyzer.Shanten(c, ctx.Melds.Count, TwGame.SetCount) == -1) waits++;
            c[k]--;
        }
        return waits;
    }

    static TwScore Score(TwWinContext ctx, Decomposition d, bool singleWait)
    {
        var sets = d.Sets.Concat(ctx.Melds.Select(m => new SetInfo(m.Type, m.Tile, m.Concealed))).ToList();
        var pungs = sets.Where(s => s.Type != MeldType.Chow).ToList();
        var kinds = sets.Select(s => s.Tile).Append(d.Pair).ToList();
        int suits = kinds.Where(Tiles.IsSuited).Select(k => k / 9).Distinct().Count();
        bool honours = kinds.Any(Tiles.IsHonor);
        bool concealed = ctx.Melds.All(m => m.Concealed);
        bool allClaimed = ctx.Melds.Count == TwGame.SetCount && ctx.Melds.All(m => !m.Concealed);

        var items = new List<TwItem>();
        switch (ctx.Blessing)
        {
            // These already mean a concealed hand (and, for the first two, a self-drawn one).
            case TwBlessing.Heaven: items.Add(T.Heaven); break;
            case TwBlessing.Earth: items.Add(T.Earth); break;
            case TwBlessing.Man: items.Add(T.Man); break;
            default:
                if (allClaimed) items.Add(ctx.SelfDrawn ? T.HalfMelded : T.AllMelded);
                if (concealed && ctx.SelfDrawn) items.Add(T.ConcealedSelfDrawn);
                else if (concealed) items.Add(T.Concealed);
                else if (ctx.SelfDrawn) items.Add(T.SelfDrawn);
                break;
        }

        if (pungs.Count == 0 && !Tiles.IsHonor(d.Pair) && ctx.Flowers.Count == 0 && !ctx.SelfDrawn && !singleWait)
            items.Add(T.AllChows);

        if (suits == 0) items.Add(T.AllHonours);
        else
        {
            if (pungs.Count == TwGame.SetCount) items.Add(T.AllPungs);
            if (suits == 1) items.Add(honours ? T.MixedSuit : T.PureSuit);
        }

        int hidden = pungs.Count(s => s.Concealed);
        // A pung completed by someone else's tile is not concealed, unless that tile fits the pair or a chow instead.
        if (!ctx.SelfDrawn && d.Pair != ctx.WinTile
            && !d.Sets.Any(s => s.Type == MeldType.Chow && ctx.WinTile >= s.Tile && ctx.WinTile <= s.Tile + 2))
            hidden--;
        if (hidden == 5) items.Add(T.FiveConcealed);
        else if (hidden == 4) items.Add(T.FourConcealed);
        else if (hidden == 3) items.Add(T.ThreeConcealed);

        int dragons = pungs.Count(s => Tiles.IsDragon(s.Tile));
        if (dragons == 3) items.Add(T.BigDragons);
        else if (dragons == 2 && Tiles.IsDragon(d.Pair)) items.Add(T.SmallDragons);
        else for (int i = 0; i < dragons; i++) items.Add(T.Dragon);

        int winds = pungs.Count(s => Tiles.IsWind(s.Tile));
        if (winds == 4) items.Add(T.BigWinds);
        else if (winds == 3 && Tiles.IsWind(d.Pair)) items.Add(T.SmallWinds);
        else
        {
            if (pungs.Any(s => s.Tile == Tiles.WindTile(ctx.SeatWind))) items.Add(T.SeatWind);
            if (pungs.Any(s => s.Tile == Tiles.WindTile(ctx.PrevailingWind))) items.Add(T.RoundWind);
        }

        // A full set of four counts instead of the player's own flower in it.
        foreach (var set in ctx.Flowers.GroupBy(TwTiles.FlowerSet))
        {
            if (set.Count() == 4) items.Add(T.FlowerSet);
            else if (set.Any(f => TwTiles.FlowerSeat(f) == ctx.SeatWind)) items.Add(T.SeatFlower);
        }

        if (singleWait && !allClaimed && ctx.Blessing != TwBlessing.Heaven) items.Add(T.SingleWait);
        if (ctx.LastTile) items.Add(ctx.SelfDrawn ? T.LastDraw : T.LastDiscard);
        if (ctx.Replacement && ctx.Blessing != TwBlessing.Heaven) items.Add(T.Replacement);
        if (ctx.RobbingKong) items.Add(T.RobbingKong);
        return new TwScore(items, items.Sum(i => i.Tai));
    }
}
