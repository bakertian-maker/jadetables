namespace GameWeb.Games.ThreeKingdoms;

public enum TkKind { Court, City, Pass, Works, Stratagem, Fortune, Levy, Dungeon, Garden, Huarong }

public enum TkProvince { Nanzhong, Xiliang, Jiangdong, Yizhou, Jingzhou, Hebei, Zhongyuan, Sili }

/// <summary>The kingdom colour a province is drawn in.</summary>
public enum TkRealm { Shu, Wei, Wu, Contested, Imperial }

/// <summary>The special building in a city's one plot: 市集, 酒楼, 乐坊, 民居.</summary>
public enum TkBuilding { None, Market, Tavern, MusicHouse, Housing }

/// <param name="Name">English name (pinyin for cities).</param>
/// <param name="Price">What it costs to buy; 0 for spaces nobody can own.</param>
public sealed record TkSpace(int Index, TkKind Kind, string Name, string Hans, string Hant, int Price = 0, TkProvince? Province = null)
{
    public bool CanOwn => Price > 0;
    public bool IsCity => Kind == TkKind.City;
    public int UpgradeCost => Price / 2;
    public int MortgageValue => Price / 2;
    /// <summary>What it costs to buy a mortgaged space back: 110% of the mortgage.</summary>
    public int RedeemCost => TkBoard.Round5(MortgageValue * 1.1);
    /// <summary>What the court pays for a stage that is sold back.</summary>
    public int StageValue => TkBoard.Round5(UpgradeCost / 2.0);
    /// <summary>The price with 三顾茅庐: a fifth less.</summary>
    public int VisitPrice => TkBoard.Round5(Price * 0.8);

    /// <summary>A city's toll as a percentage of its price, by stage.</summary>
    public static readonly int[] TollPercent = [10, 35, 85, 145, 225];

    public const int MarketPercent = 4, TavernPercent = 100;
    public const int HousingCostPercent = 40;
    /// <summary>What a special building costs here: as much as a stage, housing less.</summary>
    public int BuildingCost(TkBuilding building) => building switch
    {
        TkBuilding.None => 0,
        TkBuilding.Housing => TkBoard.Round5(UpgradeCost * HousingCostPercent / 100.0),
        _ => UpgradeCost,
    };
    /// <summary>What a market here pays its lord every month.</summary>
    public int MarketIncome => Math.Max(2, (int)Math.Round(Price * MarketPercent / 100.0, MidpointRounding.AwayFromZero));
    /// <summary>What a tavern here adds to the toll.</summary>
    public int TavernToll => TkBoard.Round5(Price * TavernPercent / 100.0);

    /// <summary>A city's toll at a stage, before any powers or cards.</summary>
    public int CityToll(int stage, bool wholeProvince)
    {
        int toll = TkBoard.Round5(Price * TollPercent[stage] / 100.0);
        return stage == 0 && wholeProvince ? toll * 2 : toll;
    }
}

/// <summary>A short way from one space straight to another.</summary>
public sealed record TkShortcut(int From, int To, string Name, string Hans, string Hant);

/// <summary>The 36 spaces along the road, from the Court west to Chang'an, south through Shu, east down the Yangtze and back round the north. All prices live here, so balance changes are one file.</summary>
public static class TkBoard
{
    public const int Size = 36, Court = 0, Dungeon = 9, Garden = 28, Huarong = 18, Luoyang = 35;
    /// <summary>City stages: 0 empty city, 1 walls, 2 barracks, 3 governor's hall, 4 capital.</summary>
    public const int Capital = 4;

    static TkSpace City(int i, string name, string hans, string hant, TkProvince p, int price) => new(i, TkKind.City, name, hans, hant, price, p);
    static TkSpace Pass(int i, string name, string hans, string hant) => new(i, TkKind.Pass, name, hans, hant, 200);
    static TkSpace Works(int i, string name, string hans, string hant) => new(i, TkKind.Works, name, hans, hant, 150);

    public static readonly IReadOnlyList<TkSpace> Spaces =
    [
        new(0, TkKind.Court, "Court", "朝堂", "朝堂"),
        Pass(1, "Tong Pass", "潼关", "潼關"),
        City(2, "Chang'an", "长安", "長安", TkProvince.Sili, 350),
        new(3, TkKind.Stratagem, "Stratagem", "锦囊", "錦囊"),
        City(4, "Tianshui", "天水", "天水", TkProvince.Xiliang, 100),
        City(5, "Longxi", "陇西", "隴西", TkProvince.Xiliang, 120),
        City(6, "Wuwei", "武威", "武威", TkProvince.Xiliang, 100),
        new(7, TkKind.Levy, "Levy", "征兵", "徵兵"),
        City(8, "Hanzhong", "汉中", "漢中", TkProvince.Yizhou, 180),
        new(9, TkKind.Dungeon, "Dungeon", "天牢", "天牢"),
        Pass(10, "Jiange Pass", "剑阁", "劍閣"),
        City(11, "Chengdu", "成都", "成都", TkProvince.Yizhou, 200),
        City(12, "Yongchang", "永昌", "永昌", TkProvince.Nanzhong, 60),
        City(13, "Jianning", "建宁", "建寧", TkProvince.Nanzhong, 60),
        City(14, "Jiangzhou", "江州", "江州", TkProvince.Yizhou, 180),
        new(15, TkKind.Fortune, "Fortune", "天时", "天時"),
        City(16, "Xiangyang", "襄阳", "襄陽", TkProvince.Jingzhou, 240),
        City(17, "Jiangling", "江陵", "江陵", TkProvince.Jingzhou, 220),
        new(18, TkKind.Huarong, "Huarong Pass", "华容道", "華容道"),
        City(19, "Changsha", "长沙", "長沙", TkProvince.Jingzhou, 220),
        Pass(20, "Red Cliffs port", "赤壁渡", "赤壁渡"),
        City(21, "Chaisang", "柴桑", "柴桑", TkProvince.Jiangdong, 140),
        City(22, "Kuaiji", "会稽", "會稽", TkProvince.Jiangdong, 140),
        City(23, "Jianye", "建业", "建業", TkProvince.Jiangdong, 160),
        City(24, "Xiapi", "下邳", "下邳", TkProvince.Zhongyuan, 300),
        new(25, TkKind.Stratagem, "Stratagem", "锦囊", "錦囊"),
        City(26, "Nanpi", "南皮", "南皮", TkProvince.Hebei, 260),
        City(27, "Beiping", "北平", "北平", TkProvince.Hebei, 260),
        new(28, TkKind.Garden, "Peach Garden", "桃园", "桃園"),
        City(29, "Ye", "邺城", "鄴城", TkProvince.Hebei, 280),
        Pass(30, "Hulao Pass", "虎牢关", "虎牢關"),
        City(31, "Xuchang", "许昌", "許昌", TkProvince.Zhongyuan, 320),
        City(32, "Wancheng", "宛城", "宛城", TkProvince.Zhongyuan, 300),
        Works(33, "Iron works", "铁官", "鐵官"),
        Works(34, "Salt works", "盐池", "鹽池"),
        City(35, "Luoyang", "洛阳", "洛陽", TkProvince.Sili, 400),
    ];

    /// <summary>The short ways across the map. A lord whose roll carries them past the start of one chooses which road to take.</summary>
    public static readonly IReadOnlyList<TkShortcut> Shortcuts =
    [
        new(2, 8, "Chencang plank road", "陈仓栈道", "陳倉棧道"),
        new(17, 20, "Yangtze by boat", "长江水路", "長江水路"),
        new(24, 31, "Central Plains road", "中原驿道", "中原驛道"),
        new(22, 27, "East Sea voyage", "东海航路", "東海航路"),
    ];

    /// <summary>Every way to go this many steps forward: the main road first, then those that use a shortcut.
    /// Two ways that end on the same space are one choice: the Yangtze and the sea together save as much as the Central Plains road.</summary>
    public static IReadOnlyList<IReadOnlyList<int>> Roads(int from, int steps)
    {
        var roads = new List<IReadOnlyList<int>>();
        Walk(from, []);
        return roads;

        void Walk(int at, List<int> path)
        {
            if (path.Count == steps) { if (!roads.Any(r => r[^1] == path[^1])) roads.Add(path); return; }
            Walk((at + 1) % Size, [.. path, (at + 1) % Size]);
            foreach (var s in Shortcuts)
                if (s.From == at) Walk(s.To, [.. path, s.To]);
        }
    }

    /// <summary>The spaces a roll can end on. More than one when the way passes a shortcut.</summary>
    public static IReadOnlyList<int> Ends(int from, int steps) => EndsOf[from][steps];
    static readonly int[][][] EndsOf = Enumerable.Range(0, Size)
        .Select(from => Enumerable.Range(0, 13).Select(steps => Roads(from, steps).Select(r => steps == 0 ? from : r[^1]).ToArray()).ToArray()).ToArray();

    /// <summary>The Yangtze shortcut and the voyage go by water.</summary>
    public static bool IsBoatTrip(int from, int to) => from == Shortcuts[1].From && to == Shortcuts[1].To || IsSeaTrip(from, to);
    /// <summary>The voyage up the coast, from 会稽 to 北平.</summary>
    public static bool IsSeaTrip(int from, int to) => from == Shortcuts[3].From && to == Shortcuts[3].To;

    /// <summary>The shortcuts used on a way that starts from a space.</summary>
    public static IEnumerable<TkShortcut> ShortcutsOn(int from, IReadOnlyList<int> path) =>
        Shortcuts.Where(s => Enumerable.Range(0, path.Count).Any(i => path[i] == s.To && (i == 0 ? from : path[i - 1]) == s.From));

    static readonly int[][] ByProvince = Enum.GetValues<TkProvince>()
        .Select(p => Spaces.Where(s => s.Province == p).Select(s => s.Index).ToArray()).ToArray();

    public static IReadOnlyList<int> CitiesOf(TkProvince province) => ByProvince[(int)province];

    public static TkRealm RealmOf(TkProvince province) => province switch
    {
        TkProvince.Nanzhong or TkProvince.Yizhou => TkRealm.Shu,
        TkProvince.Jiangdong => TkRealm.Wu,
        TkProvince.Jingzhou => TkRealm.Contested,
        TkProvince.Sili => TkRealm.Imperial,
        _ => TkRealm.Wei,
    };

    /// <summary>The city a lord starts with, when a game is played with home cities, and the money that comes with it. Zhuge Liang led his northern campaigns from Hanzhong.</summary>
    /// <remarks>Some homes are much better than their price. The money makes up for it: measured over thousands of games between computer lords, everybody wins about as often.</remarks>
    public static (int City, int Money) HomeOf(TkLord lord) => lord switch
    {
        TkLord.CaoCao => (31, 150),     // Xuchang
        TkLord.LiuBei => (11, 50),     // Chengdu
        TkLord.SunQuan => (23, 220),    // Jianye
        TkLord.YuanShao => (29, 220),   // Ye
        TkLord.LuBu => (24, 150),       // Xiapi
        _ => (8, 130),                  // Hanzhong
    };

    /// <summary>Pass toll by how many passes the owner has.</summary>
    public static readonly int[] PassToll = [0, 25, 50, 100, 200];

    /// <summary>Rounds to the nearest 5.</summary>
    public static int Round5(double sum) => (int)Math.Round(sum / 5, MidpointRounding.AwayFromZero) * 5;
}
