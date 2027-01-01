using System.Globalization;
using System.Text;

namespace GameWeb.Games.ThreeKingdoms;

/// <param name="Course">The river as an SVG path, flowing downstream.</param>
/// <param name="Width">In the units of the board.</param>
public sealed record TkRiver(string Course, double Width, bool Yellow);
public sealed record TkLake(double X, double Y, double Rx, double Ry);

/// <summary>
/// Where the spaces lie on the map, 160 units wide and 100 high. A phone shows a part of it at a time.
/// Resources/build_three_kingdoms_map.py reads these points to keep its mountains off the road, so run it after moving any.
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

    /// <summary>The rivers of the painted map (map.webp). Resources/build_three_kingdoms_map.py paints them from this list, and
    /// gameweb.moveWater lets the water flow along them, so run that script after changing any.</summary>
    public static readonly IReadOnlyList<TkRiver> PaintedRivers =
    [
        new(Through([(22.5, 21.5), (26.5, 26.5), (34, 25.5), (40, 28.5), (45, 30), (50, 34.5), (56, 35.2), (61, 33.5), (67, 31.5), (70.5, 28), (74, 22), (79, 18.5), (85, 19.5),
            (90.5, 23.5), (88, 29), (86.5, 34), (89, 38.5), (94, 40), (101, 37.8), (108, 36.5), (113, 35), (117, 30.5), (122, 29), (128, 28.2), (135.5, 29.8)]), 2.3, true),
        new(Through([(14, 49.2), (20.5, 49), (25.5, 52), (29, 57.5), (34, 61), (41, 61.2), (44, 65), (49, 67), (56, 65), (62, 62), (68, 59.7), (74, 60.5), (78.5, 64), (80.5, 69),
            (85, 73), (92, 71.5), (98, 67.5), (104, 66.8), (111, 68.8), (115, 65), (120, 63.5), (127, 61.5), (134, 60), (140, 62), (143, 62.5)]), 2.6, false),
        new(Through([(41, 52), (46, 55), (52, 56.6), (58, 56), (64, 56.6), (70, 55.6), (75, 58), (77.5, 62.5)]), 1.2, false),        // 汉水
        new(Through([(93, 49), (97, 53), (102, 56), (108, 57.4), (114, 56.4), (121, 57.4), (128, 56), (135, 55.6), (142, 56.2)]), 1.3, false),    // 淮河
        new(Through([(80, 81), (82.5, 77.5), (82, 73.5), (83, 71.5)]), 1.1, false),        // 洞庭湖口
        new(Through([(106.5, 81), (105.5, 77), (106.5, 72), (106, 67.6)]), 1.1, false),    // 鄱阳湖口
        new(Through([(65.5, 76.2), (69.5, 76.4), (74, 75.2), (79, 74.9), (83, 73.6), (86.5, 72.4)]), 1.7, false),    // 长江水路, the shortcut from 江陵 to 赤壁渡
    ];

    /// <summary>东海航路: a track from 会稽 to its harbour (the first three points), up the coast by sea, and a track from the northern harbour to 北平
    /// (the last three). build_three_kingdoms_map.py paints it.</summary>
    public static readonly IReadOnlyList<(double X, double Y)> SeaLane =
    [
        (117, 79), (121.5, 80.2), (126.6, 79.6), (130.5, 79.4), (136, 77.5), (143, 73.5), (149, 67.5), (150, 60), (148.5, 51), (146.5, 43), (147.3, 35.5),
        (147.5, 28), (146.5, 22), (143, 18.8), (137.4, 18.6), (131.5, 16), (125, 12),
    ];

    /// <summary>洞庭湖 and 鄱阳湖: the middle, and half the width and height.</summary>
    public static readonly IReadOnlyList<TkLake> Lakes = [new TkLake(79.5, 81.5, 3.6, 2.2), new TkLake(106.5, 82.5, 2.8, 3.2)];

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

    /// <summary>Points along one of the curves above, close together.</summary>
    static List<(double X, double Y)> Sample(string path)
    {
        var n = path.Split(['M', 'C', ' '], StringSplitOptions.RemoveEmptyEntries).Select(v => double.Parse(v, CultureInfo.InvariantCulture)).ToArray();
        var points = new List<(double, double)> { (n[0], n[1]) };
        for (int i = 0; i + 7 < n.Length; i += 6)
            for (int s = 1; s <= 12; s++)
            {
                double t = s / 12d, o = 1 - t, a = o * o * o, b = 3 * o * o * t, c = 3 * o * t * t, d = t * t * t;
                points.Add((a * n[i] + b * n[i + 2] + c * n[i + 4] + d * n[i + 6], a * n[i + 1] + b * n[i + 3] + c * n[i + 5] + d * n[i + 7]));
            }
        return points;
    }

    static readonly List<(double X, double Y)> RoadPoints = Sample(Road);

    /// <summary>The way between two spaces that follow each other, by the bends of the painted road: "x y x y …" in percent of the map.
    /// Empty if no road joins them.</summary>
    public static string Way(int from, int to)
    {
        int n = Points.Count;
        List<(double X, double Y)> way;
        if (from < 0 || from >= n || to < 0 || to >= n) return "";
        if (to == (from + 1) % n) way = RoadPoints.GetRange(from * 12, 13);
        else if (from == (to + 1) % n) { way = RoadPoints.GetRange(to * 12, 13); way.Reverse(); }
        else if (TkBoard.IsSeaTrip(from, to)) way = Sample(Through([.. SeaLane]));
        else if (TkBoard.IsBoatTrip(from, to))
        {
            way = [Points[from], .. Sample(PaintedRivers[^1].Course).Where(p => p.X > Points[from].X + 1 && p.X < Points[to].X - 1), Points[to]];
        }
        else if (TkBoard.Shortcuts.Any(s => s.From == from && s.To == to))
        {
            // Bends as in build_three_kingdoms_map.py (plank_road and post_road)
            var (a, b) = (Points[from], Points[to]);
            double dx = b.X - a.X, dy = b.Y - a.Y, d = Math.Sqrt(dx * dx + dy * dy);
            way = Enumerable.Range(0, 21).Select(i =>
            {
                double t = i / 20d, bend = from == TkBoard.Shortcuts[0].From ? .75 * Math.Sin(t * 15) * Math.Sin(t * Math.PI) : .7 * Math.Sin(t * Math.PI * 2);
                return (a.X + dx * t - dy / d * bend, a.Y + dy * t + dx / d * bend);
            }).ToList();
        }
        else return "";
        return string.Join(' ', way.Select(p => F($"{p.X / Width * 100:0.##} {p.Y / Height * 100:0.##}")));
    }

    public static string Line(TkShortcut s) => F($"M{Points[s.From].X} {Points[s.From].Y}L{Points[s.To].X} {Points[s.To].Y}");

    /// <summary>CSS position of a point on the map.</summary>
    public static string At(double x, double y) => F($"left:{x / Width * 100:0.##}%;top:{y / Height * 100:0.##}%");

    static string F(FormattableString s) => s.ToString(CultureInfo.InvariantCulture);
}
