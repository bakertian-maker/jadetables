using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Riichi;

/// <summary>A yaku (scoring pattern) with its names. OpenHan 0 means the hand must be concealed.</summary>
public sealed record RcYaku(string Key, string Name, string Romaji, string Hant, string Hans, int ClosedHan, int OpenHan, bool Yakuman = false);

/// <summary>One line of a score: a yaku, or dora with how many.</summary>
public sealed record RcScoreItem(RcYaku Yaku, int Han);

public enum RcLimit { None, Mangan, Haneman, Baiman, Sanbaiman, CountedYakuman, Yakuman }

/// <summary>A scored winning hand. <paramref name="Basic"/> is the basic points (fu × 2^(han+2), or the limit).</summary>
public sealed record RcScore(IReadOnlyList<RcScoreItem> Items, int Han, int Fu, int Yakuman, int Basic, RcLimit Limit);

public enum RcWait { Ryanmen, Kanchan, Penchan, Tanki, Shanpon }

public sealed class RcWinContext
{
    /// <summary>Concealed kinds, winning tile included.</summary>
    public required int[] Concealed { get; init; }
    public required IReadOnlyList<RcMeld> Melds { get; init; }
    public required int WinKind { get; init; }
    public bool SelfDrawn { get; init; }
    public int SeatWind { get; init; }
    public int RoundWind { get; init; }
    public bool Riichi { get; init; }
    public bool DoubleRiichi { get; init; }
    public bool Ippatsu { get; init; }
    /// <summary>Won by drawing the last tile of the wall (haitei) …</summary>
    public bool LastDraw { get; init; }
    /// <summary>… or on the last discard (houtei).</summary>
    public bool LastDiscard { get; init; }
    public bool Rinshan { get; init; }
    public bool Chankan { get; init; }
    public bool Tenhou { get; init; }
    public bool Chiihou { get; init; }
    /// <summary>The dora kinds (one entry per indicator; the same kind can appear twice).</summary>
    public IReadOnlyList<int> Dora { get; init; } = [];
    public IReadOnlyList<int> UraDora { get; init; } = [];
    /// <summary>Red fives among the hand's tiles and melds.</summary>
    public int RedFives { get; init; }
}

/// <summary>
/// Riichi scoring, as played on most online tables: yaku (at least one needed to win), fu, han, dora and
/// limit hands, with counted yakuman at 13 han. Double yakuman come only from combining two yakuman.
/// </summary>
public static class RcScoring
{
    public static class Y
    {
        public static readonly RcYaku Riichi = new("riichi", "Riichi", "Riichi", "立直", "立直", 1, 0);
        public static readonly RcYaku DoubleRiichi = new("double-riichi", "Double riichi", "Daburu riichi", "兩立直", "两立直", 2, 0);
        public static readonly RcYaku Ippatsu = new("ippatsu", "One-shot win", "Ippatsu", "一發", "一发", 1, 0);
        public static readonly RcYaku Tsumo = new("tsumo", "Concealed self-draw", "Menzen tsumo", "門前清自摸和", "门前清自摸和", 1, 0);
        public static readonly RcYaku Pinfu = new("pinfu", "All runs, no points", "Pinfu", "平和", "平和", 1, 0);
        public static readonly RcYaku Iipeikou = new("iipeikou", "Two identical runs", "Iipeikou", "一盃口", "一杯口", 1, 0);
        public static readonly RcYaku Tanyao = new("tanyao", "All simples", "Tanyao", "斷么九", "断幺九", 1, 1);
        public static readonly RcYaku White = new("haku", "Dragon: white", "Yakuhai haku", "役牌 白", "役牌 白", 1, 1);
        public static readonly RcYaku Green = new("hatsu", "Dragon: green", "Yakuhai hatsu", "役牌 發", "役牌 发", 1, 1);
        public static readonly RcYaku Red = new("chun", "Dragon: red", "Yakuhai chun", "役牌 中", "役牌 中", 1, 1);
        public static readonly RcYaku SeatWind = new("seat-wind", "Seat wind", "Jikaze", "自風", "自风", 1, 1);
        public static readonly RcYaku RoundWind = new("round-wind", "Round wind", "Bakaze", "場風", "场风", 1, 1);
        public static readonly RcYaku LastDraw = new("haitei", "Win on the last tile", "Haitei raoyue", "海底摸月", "海底摸月", 1, 1);
        public static readonly RcYaku LastDiscard = new("houtei", "Win on the last discard", "Houtei raoyui", "河底撈魚", "河底捞鱼", 1, 1);
        public static readonly RcYaku Rinshan = new("rinshan", "Win on a kan replacement", "Rinshan kaihou", "嶺上開花", "岭上开花", 1, 1);
        public static readonly RcYaku Chankan = new("chankan", "Robbing a kan", "Chankan", "搶槓", "抢杠", 1, 1);
        public static readonly RcYaku SevenPairs = new("chiitoitsu", "Seven pairs", "Chiitoitsu", "七對子", "七对子", 2, 0);
        public static readonly RcYaku Sanshoku = new("sanshoku", "Mixed triple run", "Sanshoku doujun", "三色同順", "三色同顺", 2, 1);
        public static readonly RcYaku Ittsu = new("ittsu", "Pure straight", "Ittsu", "一氣通貫", "一气通贯", 2, 1);
        public static readonly RcYaku Chanta = new("chanta", "Terminals and honours in every set", "Chanta", "混全帶么九", "混全带幺九", 2, 1);
        public static readonly RcYaku Toitoi = new("toitoi", "All triplets", "Toitoi", "對對和", "对对和", 2, 2);
        public static readonly RcYaku Sanankou = new("sanankou", "Three concealed triplets", "Sanankou", "三暗刻", "三暗刻", 2, 2);
        public static readonly RcYaku SanshokuDoukou = new("sanshoku-doukou", "Triple triplets", "Sanshoku doukou", "三色同刻", "三色同刻", 2, 2);
        public static readonly RcYaku Sankantsu = new("sankantsu", "Three kans", "Sankantsu", "三槓子", "三杠子", 2, 2);
        public static readonly RcYaku Shousangen = new("shousangen", "Little three dragons", "Shousangen", "小三元", "小三元", 2, 2);
        public static readonly RcYaku Honroutou = new("honroutou", "All terminals and honours", "Honroutou", "混老頭", "混老头", 2, 2);
        public static readonly RcYaku Honitsu = new("honitsu", "Half flush", "Honitsu", "混一色", "混一色", 3, 2);
        public static readonly RcYaku Junchan = new("junchan", "Terminals in every set", "Junchan", "純全帶么九", "纯全带幺九", 3, 2);
        public static readonly RcYaku Ryanpeikou = new("ryanpeikou", "Twice two identical runs", "Ryanpeikou", "二盃口", "二杯口", 3, 0);
        public static readonly RcYaku Chinitsu = new("chinitsu", "Full flush", "Chinitsu", "清一色", "清一色", 6, 5);

        public static readonly RcYaku Kokushi = new("kokushi", "Thirteen orphans", "Kokushi musou", "國士無雙", "国士无双", 13, 0, true);
        public static readonly RcYaku Suuankou = new("suuankou", "Four concealed triplets", "Suuankou", "四暗刻", "四暗刻", 13, 0, true);
        public static readonly RcYaku Daisangen = new("daisangen", "Big three dragons", "Daisangen", "大三元", "大三元", 13, 13, true);
        public static readonly RcYaku Shousuushii = new("shousuushii", "Little four winds", "Shousuushii", "小四喜", "小四喜", 13, 13, true);
        public static readonly RcYaku Daisuushii = new("daisuushii", "Big four winds", "Daisuushii", "大四喜", "大四喜", 13, 13, true);
        public static readonly RcYaku Tsuuiisou = new("tsuuiisou", "All honours", "Tsuuiisou", "字一色", "字一色", 13, 13, true);
        public static readonly RcYaku Chinroutou = new("chinroutou", "All terminals", "Chinroutou", "清老頭", "清老头", 13, 13, true);
        public static readonly RcYaku Ryuuiisou = new("ryuuiisou", "All green", "Ryuuiisou", "綠一色", "绿一色", 13, 13, true);
        public static readonly RcYaku Chuuren = new("chuuren", "Nine gates", "Chuuren poutou", "九蓮寶燈", "九莲宝灯", 13, 0, true);
        public static readonly RcYaku Suukantsu = new("suukantsu", "Four kans", "Suukantsu", "四槓子", "四杠子", 13, 13, true);
        public static readonly RcYaku Tenhou = new("tenhou", "Blessing of heaven", "Tenhou", "天和", "天和", 13, 0, true);
        public static readonly RcYaku Chiihou = new("chiihou", "Blessing of earth", "Chiihou", "地和", "地和", 13, 0, true);

        public static readonly RcYaku Dora = new("dora", "Dora", "Dora", "寶牌", "宝牌", 1, 1);
        public static readonly RcYaku RedDora = new("aka-dora", "Red fives", "Aka dora", "赤寶牌", "赤宝牌", 1, 1);
        public static readonly RcYaku UraDora = new("ura-dora", "Ura dora", "Ura dora", "裏寶牌", "里宝牌", 1, 1);
    }

    /// <summary>Every yaku, in the order shown on the rules page.</summary>
    public static readonly RcYaku[] AllYaku =
    [
        Y.Riichi, Y.Ippatsu, Y.Tsumo, Y.Pinfu, Y.Iipeikou, Y.Tanyao, Y.White, Y.Green, Y.Red, Y.SeatWind, Y.RoundWind,
        Y.LastDraw, Y.LastDiscard, Y.Rinshan, Y.Chankan,
        Y.DoubleRiichi, Y.SevenPairs, Y.Sanshoku, Y.Ittsu, Y.Chanta, Y.Toitoi, Y.Sanankou, Y.SanshokuDoukou, Y.Sankantsu, Y.Shousangen, Y.Honroutou,
        Y.Honitsu, Y.Junchan, Y.Ryanpeikou, Y.Chinitsu,
        Y.Kokushi, Y.Suuankou, Y.Daisangen, Y.Shousuushii, Y.Daisuushii, Y.Tsuuiisou, Y.Chinroutou, Y.Ryuuiisou, Y.Chuuren, Y.Suukantsu, Y.Tenhou, Y.Chiihou,
    ];

    static readonly int[] GreenKinds = [19, 20, 21, 23, 25, Tiles.Green];   // 2 3 4 6 8 bamboo and green dragon

    /// <summary>Scores a complete hand the best way it can be read; null if it isn't complete or has no yaku.</summary>
    public static RcScore? Evaluate(RcWinContext ctx)
    {
        var c = ctx.Concealed;
        var options = new List<RcScore>();
        if (ctx.Melds.Count == 0 && HandAnalyzer.IsThirteenOrphans(c))
            options.Add(YakumanScore([Y.Kokushi, .. Blessings(ctx)]));
        if (ctx.Melds.Count == 0 && RcHand.IsSevenPairs(c) && SevenPairs(ctx) is { } sp)
            options.Add(sp);
        foreach (var d in HandAnalyzer.Decompose(c))
            foreach (var (index, wait) in Placements(d, ctx.WinKind))
                if (Standard(ctx, d, index, wait) is { } s) options.Add(s);
        return options.Count == 0 ? null
            : options.OrderByDescending(s => s.Yakuman).ThenByDescending(s => s.Basic).ThenByDescending(s => s.Han).ThenByDescending(s => s.Fu).First();
    }

    static IEnumerable<RcYaku> Blessings(RcWinContext ctx)
    {
        if (ctx.Tenhou) yield return Y.Tenhou;
        if (ctx.Chiihou) yield return Y.Chiihou;
    }

    /// <summary>Where the winning tile can sit in a reading: the pair (-1) or a set, and the wait that makes.</summary>
    static IEnumerable<(int Index, RcWait Wait)> Placements(Decomposition d, int win)
    {
        if (d.Pair == win) yield return (-1, RcWait.Tanki);
        for (int i = 0; i < d.Sets.Count; i++)
        {
            var s = d.Sets[i];
            if (s.Type == MeldType.Pung && s.Tile == win) yield return (i, RcWait.Shanpon);
            else if (s.Type == MeldType.Chow && win >= s.Tile && win <= s.Tile + 2)
            {
                int r = s.Tile % 9;
                var wait = win == s.Tile + 1 ? RcWait.Kanchan
                    : (win == s.Tile + 2 && r == 0) || (win == s.Tile && r == 6) ? RcWait.Penchan
                    : RcWait.Ryanmen;
                yield return (i, wait);
            }
        }
    }

    readonly record struct Set(MeldType Type, int Tile, bool Concealed, bool Kong);

    static bool HasTerminalOrHonour(Set s) => s.Type == MeldType.Chow
        ? s.Tile % 9 == 0 || s.Tile % 9 == 6
        : Tiles.IsTerminalOrHonor(s.Tile);

    static IEnumerable<int> KindsOf(Set s) => s.Type == MeldType.Chow ? [s.Tile, s.Tile + 1, s.Tile + 2] : [s.Tile];

    static RcScore? Standard(RcWinContext ctx, Decomposition d, int winIndex, RcWait wait)
    {
        // A triplet finished with someone else's discard counts as open.
        var sets = d.Sets.Select((s, i) => new Set(s.Type, s.Tile, !(i == winIndex && s.Type == MeldType.Pung && !ctx.SelfDrawn), false))
            .Concat(ctx.Melds.Select(m => new Set(m.Type == MeldType.Chow ? MeldType.Chow : MeldType.Pung, m.Kind, m.Concealed, m.Type == MeldType.Kong)))
            .ToList();
        bool closed = ctx.Melds.All(m => m.Concealed);
        var pungs = sets.Where(s => s.Type != MeldType.Chow).ToList();
        var chows = sets.Where(s => s.Type == MeldType.Chow).ToList();
        var kinds = sets.SelectMany(KindsOf).Append(d.Pair).ToList();
        int suitCount = kinds.Where(Tiles.IsSuited).Select(k => k / 9).Distinct().Count();
        bool honours = kinds.Any(Tiles.IsHonor);
        int concealedPungs = pungs.Count(s => s.Concealed);
        int kongs = sets.Count(s => s.Kong);
        int seatWind = Tiles.WindTile(ctx.SeatWind), roundWind = Tiles.WindTile(ctx.RoundWind);

        // ---- Yakuman
        var yakuman = new List<RcYaku>(Blessings(ctx));
        if (concealedPungs == 4) yakuman.Add(Y.Suuankou);
        if (pungs.Count(s => Tiles.IsDragon(s.Tile)) == 3) yakuman.Add(Y.Daisangen);
        int windPungs = pungs.Count(s => Tiles.IsWind(s.Tile));
        if (windPungs == 4) yakuman.Add(Y.Daisuushii);
        else if (windPungs == 3 && Tiles.IsWind(d.Pair)) yakuman.Add(Y.Shousuushii);
        if (kinds.All(Tiles.IsHonor)) yakuman.Add(Y.Tsuuiisou);
        if (kinds.All(Tiles.IsTerminal)) yakuman.Add(Y.Chinroutou);
        if (kinds.All(k => GreenKinds.Contains(k))) yakuman.Add(Y.Ryuuiisou);
        if (ctx.Melds.Count == 0 && IsNineGates(ctx.Concealed)) yakuman.Add(Y.Chuuren);
        if (kongs == 4) yakuman.Add(Y.Suukantsu);
        if (yakuman.Count > 0) return YakumanScore(yakuman);

        // ---- Yaku
        var items = new List<RcScoreItem>();
        void Add(RcYaku y) { int han = closed ? y.ClosedHan : y.OpenHan; if (han > 0) items.Add(new RcScoreItem(y, han)); }

        if (ctx.DoubleRiichi) Add(Y.DoubleRiichi);
        else if (ctx.Riichi) Add(Y.Riichi);
        if (ctx.Ippatsu) Add(Y.Ippatsu);
        if (closed && ctx.SelfDrawn) Add(Y.Tsumo);

        bool valuePair = Tiles.IsDragon(d.Pair) || d.Pair == seatWind || d.Pair == roundWind;
        bool pinfu = closed && ctx.Melds.Count == 0 && pungs.Count == 0 && !valuePair && wait == RcWait.Ryanmen;
        if (pinfu) Add(Y.Pinfu);
        if (kinds.All(k => !Tiles.IsTerminalOrHonor(k))) Add(Y.Tanyao);

        if (closed && ctx.Melds.Count == 0)
        {
            int identical = chows.GroupBy(s => s.Tile).Sum(g => g.Count() / 2);
            if (identical == 2) Add(Y.Ryanpeikou);
            else if (identical == 1) Add(Y.Iipeikou);
        }

        foreach (var p in pungs)
        {
            if (p.Tile == Tiles.White) Add(Y.White);
            else if (p.Tile == Tiles.Green) Add(Y.Green);
            else if (p.Tile == Tiles.Red) Add(Y.Red);
            if (p.Tile == seatWind) Add(Y.SeatWind);
            if (p.Tile == roundWind) Add(Y.RoundWind);
        }

        var chowStarts = chows.Select(s => s.Tile).ToHashSet();
        if (Enumerable.Range(0, 7).Any(r => chowStarts.Contains(r) && chowStarts.Contains(9 + r) && chowStarts.Contains(18 + r))) Add(Y.Sanshoku);
        if (Enumerable.Range(0, 3).Any(suit => chowStarts.Contains(suit * 9) && chowStarts.Contains(suit * 9 + 3) && chowStarts.Contains(suit * 9 + 6))) Add(Y.Ittsu);

        bool outside = chows.Count > 0 && sets.All(HasTerminalOrHonour) && Tiles.IsTerminalOrHonor(d.Pair);
        if (outside) Add(honours ? Y.Chanta : Y.Junchan);

        if (pungs.Count == 4) Add(Y.Toitoi);
        if (concealedPungs == 3) Add(Y.Sanankou);
        var pungKinds = pungs.Select(s => s.Tile).ToHashSet();
        if (Enumerable.Range(0, 9).Any(r => pungKinds.Contains(r) && pungKinds.Contains(9 + r) && pungKinds.Contains(18 + r))) Add(Y.SanshokuDoukou);
        if (kongs == 3) Add(Y.Sankantsu);
        if (pungs.Count(s => Tiles.IsDragon(s.Tile)) == 2 && Tiles.IsDragon(d.Pair)) Add(Y.Shousangen);
        if (kinds.All(Tiles.IsTerminalOrHonor)) Add(Y.Honroutou);
        if (suitCount == 1) Add(honours ? Y.Honitsu : Y.Chinitsu);

        Situational(ctx, Add);
        if (items.Count == 0) return null;

        // ---- Fu
        int fu;
        if (pinfu) fu = ctx.SelfDrawn ? 20 : 30;
        else
        {
            fu = 20;
            if (closed && !ctx.SelfDrawn) fu += 10;
            if (ctx.SelfDrawn) fu += 2;
            foreach (var p in pungs)
            {
                int v = Tiles.IsTerminalOrHonor(p.Tile) ? 4 : 2;
                if (p.Concealed) v *= 2;
                if (p.Kong) v *= 4;
                fu += v;
            }
            if (Tiles.IsDragon(d.Pair)) fu += 2;
            if (d.Pair == seatWind) fu += 2;
            if (d.Pair == roundWind) fu += 2;
            if (wait is RcWait.Kanchan or RcWait.Penchan or RcWait.Tanki) fu += 2;
            fu = (fu + 9) / 10 * 10;
            if (!closed && fu == 20) fu = 30;   // an open hand with no fu
        }
        return Finish(items, ctx, AllKinds(ctx), fu);
    }

    static RcScore? SevenPairs(RcWinContext ctx)
    {
        var kinds = Enumerable.Range(0, Tiles.KindCount).Where(k => ctx.Concealed[k] > 0).ToList();
        var yakuman = new List<RcYaku>(Blessings(ctx));
        if (kinds.All(Tiles.IsHonor)) yakuman.Add(Y.Tsuuiisou);
        if (yakuman.Count > 0) return YakumanScore(yakuman);

        var items = new List<RcScoreItem>();
        void Add(RcYaku y) { if (y.ClosedHan > 0) items.Add(new RcScoreItem(y, y.ClosedHan)); }
        Add(Y.SevenPairs);
        if (ctx.DoubleRiichi) Add(Y.DoubleRiichi);
        else if (ctx.Riichi) Add(Y.Riichi);
        if (ctx.Ippatsu) Add(Y.Ippatsu);
        if (ctx.SelfDrawn) Add(Y.Tsumo);
        if (kinds.All(k => !Tiles.IsTerminalOrHonor(k))) Add(Y.Tanyao);
        if (kinds.All(Tiles.IsTerminalOrHonor)) Add(Y.Honroutou);
        int suits = kinds.Where(Tiles.IsSuited).Select(k => k / 9).Distinct().Count();
        if (suits == 1) Add(kinds.Any(Tiles.IsHonor) ? Y.Honitsu : Y.Chinitsu);
        Situational(ctx, Add);
        return Finish(items, ctx, AllKinds(ctx), 25);
    }

    static void Situational(RcWinContext ctx, Action<RcYaku> add)
    {
        if (ctx.LastDraw) add(Y.LastDraw);
        if (ctx.LastDiscard) add(Y.LastDiscard);
        if (ctx.Rinshan) add(Y.Rinshan);
        if (ctx.Chankan) add(Y.Chankan);
    }

    /// <summary>1112345678999 in one suit plus any one more tile of that suit, all concealed.</summary>
    static bool IsNineGates(int[] c)
    {
        for (int suit = 0; suit < 3; suit++)
        {
            int b = suit * 9;
            if (Enumerable.Range(0, Tiles.KindCount).Any(k => c[k] > 0 && (k < b || k >= b + 9))) continue;
            if (c[b] < 3 || c[b + 8] < 3) continue;
            if (Enumerable.Range(b + 1, 7).All(k => c[k] >= 1)) return true;
        }
        return false;
    }

    /// <summary>Every tile of the hand as kinds (kans count four), for counting dora.</summary>
    static List<int> AllKinds(RcWinContext ctx)
    {
        var all = new List<int>();
        for (int k = 0; k < Tiles.KindCount; k++)
            for (int n = 0; n < ctx.Concealed[k]; n++) all.Add(k);
        foreach (var m in ctx.Melds) all.AddRange(m.Tiles.Select(RcTiles.Kind));
        return all;
    }

    static RcScore Finish(List<RcScoreItem> items, RcWinContext ctx, List<int> tiles, int fu)
    {
        int dora = ctx.Dora.Sum(k => tiles.Count(t => t == k));
        int ura = ctx.Riichi || ctx.DoubleRiichi ? ctx.UraDora.Sum(k => tiles.Count(t => t == k)) : 0;
        if (dora > 0) items.Add(new RcScoreItem(Y.Dora, dora));
        if (ctx.RedFives > 0) items.Add(new RcScoreItem(Y.RedDora, ctx.RedFives));
        if (ura > 0) items.Add(new RcScoreItem(Y.UraDora, ura));
        int han = items.Sum(i => i.Han);
        var (basic, limit) = Basic(han, fu);
        return new RcScore(items, han, fu, 0, basic, limit);
    }

    static RcScore YakumanScore(List<RcYaku> yakuman) =>
        new(yakuman.Select(y => new RcScoreItem(y, 13)).ToList(), 13 * yakuman.Count, 0, yakuman.Count, 8000 * yakuman.Count, RcLimit.Yakuman);

    /// <summary>Basic points for han and fu, with the limit hands.</summary>
    public static (int Basic, RcLimit Limit) Basic(int han, int fu)
    {
        if (han >= 13) return (8000, RcLimit.CountedYakuman);
        if (han >= 11) return (6000, RcLimit.Sanbaiman);
        if (han >= 8) return (4000, RcLimit.Baiman);
        if (han >= 6) return (3000, RcLimit.Haneman);
        if (han == 5) return (2000, RcLimit.Mangan);
        int basic = fu * (1 << (han + 2));
        return basic >= 2000 ? (2000, RcLimit.Mangan) : (basic, RcLimit.None);
    }

    public static int RoundUp100(int points) => (points + 99) / 100 * 100;

    /// <summary>What a win on a discard is worth (before honba): basic × 6 for the dealer, × 4 otherwise.</summary>
    public static int RonPoints(int basic, bool dealer) => RoundUp100(basic * (dealer ? 6 : 4));

    /// <summary>What each player pays for a self-drawn win (before honba): the dealer pays double.</summary>
    public static (int FromDealer, int FromOthers) TsumoPoints(int basic, bool winnerIsDealer) =>
        winnerIsDealer ? (0, RoundUp100(basic * 2)) : (RoundUp100(basic * 2), RoundUp100(basic));
}
