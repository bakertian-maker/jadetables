using System.Globalization;
using System.Text;

namespace GameWeb.Games.ThreeKingdoms;

/// <summary>
/// Where the spaces lie on the map, 160 units wide and 100 high. A phone shows a part of it at a time.
/// Resources/draw_three_kingdoms_map.py reads these points to keep its mountains off the road, so run it after moving any.
/// </summary>
public static class TkRoute
{
    public const int Width = 160, Height = 100;

    public static readonly IReadOnlyList<(double X, double Y)> Points =
    [
        (80, 14), (66, 17), (52, 22), (53, 37), (36, 29), (27, 16),         // 朝堂 潼关 长安 锦囊 天水 陇西
        (11, 14), (20, 35), (38, 45), (24, 50), (35, 61.5), (18, 65),         // 武威 征兵 汉中 天牢 剑阁 成都
        (11, 81), (27, 87), (40, 75), (50, 63), (63, 63), (65, 76),         // 永昌 建宁 江州 天时 襄阳 江陵
        (75, 89), (89, 87), (86, 73), (100, 72), (117, 79), (115, 64),      // 华容道 长沙 赤壁渡 柴桑 会稽 建业
        (108, 51), (112, 38), (122, 26), (125, 12), (110, 9), (95, 14),     // 下邳 锦囊 南皮 北平 桃园 邺城
        (98, 30), (89, 44), (75, 51), (62, 49), (68, 32), (82, 30),         // 虎牢关 许昌 宛城 铁官 盐池 洛阳
    ];

    /// <summary>The road as an SVG path: a soft curve through every space and back to the Court.</summary>
    public static readonly string Road = Curve();

    static string Curve()
    {
        var d = new StringBuilder(F($"M{Points[0].X} {Points[0].Y}"));
        int n = Points.Count;
        for (int i = 0; i < n; i++)
        {
            var (a, b, c, e) = (Points[(i + n - 1) % n], Points[i], Points[(i + 1) % n], Points[(i + 2) % n]);
            d.Append(F($"C{b.X + (c.X - a.X) / 6:0.##} {b.Y + (c.Y - a.Y) / 6:0.##} {c.X - (e.X - b.X) / 6:0.##} {c.Y - (e.Y - b.Y) / 6:0.##} {c.X} {c.Y}"));
        }
        return d.ToString();
    }

    /// <summary>The Yellow River and the Yangtze as they run on the painted map (map.webp), so their water can move. Trace them again if that picture changes.</summary>
    public static readonly IReadOnlyList<string> PaintedRivers =
    [
        Through([(22.5, 21.5), (26.5, 26.5), (34, 25.5), (40, 28.5), (45, 30), (50, 34.5), (56, 35.2), (61, 33.5), (67, 31.5), (70.5, 28), (74, 22), (79, 18.5), (85, 19.5),
            (90.5, 23.5), (88, 29), (86.5, 34), (89, 38.5), (94, 40), (101, 37.8), (108, 36.5), (113, 35), (117, 30.5), (122, 29), (131, 27.2)]),
        Through([(14, 49.2), (20.5, 49), (25.5, 52), (29, 57.5), (34, 61), (41, 61.2), (44, 65), (49, 67), (56, 65), (62, 62), (68, 59.7), (74, 60.5), (78.5, 64), (80.5, 69),
            (85, 73), (92, 71.5), (98, 67.5), (104, 66.8), (111, 68.8), (115, 65), (120, 63.5), (127, 61.5), (134, 60), (140, 62)]),
    ];

    static string Through((double X, double Y)[] p)
    {
        var d = new StringBuilder(F($"M{p[0].X} {p[0].Y}"));
        for (int i = 0; i + 1 < p.Length; i++)
        {
            var (a, b, c, e) = (p[Math.Max(0, i - 1)], p[i], p[i + 1], p[Math.Min(p.Length - 1, i + 2)]);
            d.Append(F($"C{b.X + (c.X - a.X) / 6:0.##} {b.Y + (c.Y - a.Y) / 6:0.##} {c.X - (e.X - b.X) / 6:0.##} {c.Y - (e.Y - b.Y) / 6:0.##} {c.X} {c.Y}"));
        }
        return d.ToString();
    }

    public static string Line(TkShortcut s) => F($"M{Points[s.From].X} {Points[s.From].Y}L{Points[s.To].X} {Points[s.To].Y}");

    /// <summary>CSS position of a point on the map.</summary>
    public static string At(double x, double y) => F($"left:{x / Width * 100:0.##}%;top:{y / Height * 100:0.##}%");

    static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
