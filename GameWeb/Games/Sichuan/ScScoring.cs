using GameWeb.Games.Mahjong;

namespace GameWeb.Games.Sichuan;

/// <summary>A Sichuan scoring pattern, worth <see cref="Fan"/> doublings. Hans and Hant are its Chinese names.</summary>
public sealed record ScFan(string Name, string Hans, string Hant, int Fan, bool Limit = false);

/// <summary>The patterns of a winning hand and its fan total (already capped at the room's limit).</summary>
public sealed record ScScore(IReadOnlyList<ScFan> Items, int Fan, bool Capped)
{
    /// <summary>What each paying player owes: 1 point doubled once per fan.</summary>
    public int Points => ScScoring.Points(Fan);
}

public sealed class ScWinContext
{
    /// <summary>Concealed tile counts (length 34) including the winning tile.</summary>
    public required int[] Concealed { get; init; }
    public required IReadOnlyList<Meld> Melds { get; init; }
    public required int MissingSuit { get; init; }
    public int WinTile { get; init; } = -1;
    public bool SelfDrawn { get; init; }
    public bool KongReplacement { get; init; }
    public bool AfterKongDiscard { get; init; }
    public bool RobbingKong { get; init; }
    public bool LastTile { get; init; }
    public bool Heavenly { get; init; }
    public bool Earthly { get; init; }
    public int MaxFan { get; init; } = 4;
}

/// <summary>
/// Sichuan (血战到底) scoring: 108 tiles in three suits, no chows, and a hand may not hold the
/// suit its owner declared missing (定缺). Each fan doubles the payment; totals stop at the room's cap.
/// </summary>
public static class ScScoring
{
    public static class F
    {
        public static readonly ScFan Basic = new("Basic win", "平胡", "平胡", 0);
        public static readonly ScFan AllPungs = new("All pungs", "对对胡", "對對胡", 1);
        public static readonly ScFan PureSuit = new("Pure one suit", "清一色", "清一色", 2);
        public static readonly ScFan SevenPairs = new("Seven pairs", "七对", "七對", 2);
        public static readonly ScFan Terminals = new("Terminal in every set", "带幺九", "帶么九", 2);
        public static readonly ScFan SingleWait = new("Golden hook (single-tile wait)", "金钩钓", "金鈎釣", 1);
        public static readonly ScFan Gen = new("Root (four alike)", "根", "根", 1);
        public static readonly ScFan SelfDrawn = new("Self-drawn", "自摸", "自摸", 1);
        public static readonly ScFan KongBloom = new("Win on a kong replacement", "杠上开花", "槓上開花", 1);
        public static readonly ScFan KongDiscard = new("Win on a discard after a kong", "杠上炮", "槓上炮", 1);
        public static readonly ScFan RobKong = new("Robbing a kong", "抢杠胡", "搶槓胡", 1);
        public static readonly ScFan LastTile = new("Win on the last tile", "海底捞月", "海底撈月", 1);
        public static readonly ScFan Heavenly = new("Heavenly hand", "天胡", "天胡", 0, true);
        public static readonly ScFan Earthly = new("Earthly hand", "地胡", "地胡", 0, true);
    }

    /// <summary>Every pattern, in the order shown on the rules page.</summary>
    public static readonly ScFan[] AllPatterns =
    [
        F.Basic, F.AllPungs, F.SingleWait, F.PureSuit, F.SevenPairs, F.Terminals, F.Gen,
        F.SelfDrawn, F.KongBloom, F.KongDiscard, F.RobKong, F.LastTile, F.Heavenly, F.Earthly,
    ];

    public static int Points(int fan) => 1 << Math.Clamp(fan, 0, 10);

    /// <summary>The suit (0 characters, 1 dots, 2 bamboo) of a tile kind 0..26.</summary>
    public static int SuitOf(int tile) => tile / 9;

    public static bool HoldsSuit(IEnumerable<int> tiles, int suit) => tiles.Any(t => SuitOf(t) == suit);

    public static bool HoldsSuit(int[] counts, int suit)
    {
        if (suit is < 0 or > 2) return false;
        for (int k = suit * 9; k < suit * 9 + 9; k++) if (counts[k] > 0) return true;
        return false;
    }

    public static bool IsSevenPairs(int[] counts)
    {
        if (counts.Sum() != 14) return false;
        foreach (var c in counts) if (c % 2 != 0) return false;
        return true;
    }

    /// <summary>True if the tiles form a winning shape (ignoring the missing-suit rule).</summary>
    public static bool IsWinningShape(int[] counts, int meldCount) =>
        (meldCount == 0 && IsSevenPairs(counts)) || HandAnalyzer.Decompose(counts).Count > 0;

    /// <summary>Scores a hand; null if it is not a win (wrong shape, or it still holds the missing suit).</summary>
    public static ScScore? Evaluate(ScWinContext ctx)
    {
        var c = ctx.Concealed;
        if (HoldsSuit(c, ctx.MissingSuit)) return null;
        for (int k = 27; k < c.Length; k++) if (c[k] > 0) return null;   // no honours in Sichuan

        var all = (int[])c.Clone();
        foreach (var m in ctx.Melds) foreach (var t in m.TilesInMeld) all[t]++;
        int gen = all.Count(n => n == 4);
        int suits = Enumerable.Range(0, 3).Count(s => HoldsSuit(all, s));

        var common = new List<ScFan>();
        if (suits == 1) common.Add(F.PureSuit);
        for (int i = 0; i < gen; i++) common.Add(F.Gen);
        if (ctx.SelfDrawn) common.Add(F.SelfDrawn);
        if (ctx.KongReplacement) common.Add(F.KongBloom);
        if (ctx.AfterKongDiscard && !ctx.SelfDrawn) common.Add(F.KongDiscard);
        if (ctx.RobbingKong) common.Add(F.RobKong);
        if (ctx.LastTile && ctx.SelfDrawn) common.Add(F.LastTile);

        ScScore? best = null;
        void Consider(List<ScFan> shape)
        {
            var items = new List<ScFan>(shape);
            items.AddRange(common);
            if (ctx.Heavenly) items = [F.Heavenly];
            else if (ctx.Earthly) items = [F.Earthly];
            var score = Total(items, ctx.MaxFan);
            if (best is null || score.Fan > best.Fan) best = score;
        }

        if (ctx.Melds.Count == 0 && IsSevenPairs(c)) Consider([F.SevenPairs]);

        foreach (var d in HandAnalyzer.Decompose(c))
        {
            var shape = new List<ScFan>();
            bool allPungs = d.Sets.All(s => s.Type != MeldType.Chow) && ctx.Melds.All(m => m.IsPungLike);
            if (allPungs) shape.Add(F.AllPungs);
            if (ctx.Melds.Count == 4) shape.Add(F.SingleWait);
            bool terminals = Tiles.IsTerminal(d.Pair)
                && d.Sets.All(s => s.Type == MeldType.Chow ? s.Tile % 9 is 0 or 6 : Tiles.IsTerminal(s.Tile))
                && ctx.Melds.All(m => Tiles.IsTerminal(m.Tile));
            if (terminals) shape.Add(F.Terminals);
            Consider(shape);
        }
        return best;
    }

    static ScScore Total(List<ScFan> items, int maxFan)
    {
        if (items.Any(i => i.Limit)) return new ScScore(items, maxFan, true);
        if (items.Count == 0) items.Add(F.Basic);
        int sum = items.Sum(i => i.Fan);
        return new ScScore(items, Math.Min(sum, maxFan), sum >= maxFan);
    }

    /// <summary>
    /// The best score this 13-tile hand could win with on another player's discard, or null if it is not
    /// ready. Used at the end of a drawn hand to settle who was ready (查大叫).
    /// </summary>
    public static ScScore? BestWaitingScore(int[] counts, IReadOnlyList<Meld> melds, int missingSuit, int maxFan)
    {
        ScScore? best = null;
        for (int k = 0; k < 27; k++)
        {
            if (SuitOf(k) == missingSuit || counts[k] >= 4) continue;
            counts[k]++;
            var s = Evaluate(new ScWinContext { Concealed = counts, Melds = melds, MissingSuit = missingSuit, WinTile = k, MaxFan = maxFan });
            counts[k]--;
            if (s is not null && (best is null || s.Fan > best.Fan)) best = s;
        }
        return best;
    }
}
