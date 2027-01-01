namespace GameWeb.Games.ThreeKingdoms;

/// <summary>
/// Knows which pictures have been added to wwwroot/img/three-kingdoms (see Three_Kingdoms_Image_Prompts.md).
/// A picture that isn't there yet gets a simple drawn stand-in.
/// </summary>
public sealed class TkArt(IWebHostEnvironment environment)
{
    const string Folder = "img/three-kingdoms";
    readonly HashSet<string> _files = environment.WebRootFileProvider.GetDirectoryContents(Folder)
        .Where(f => !f.IsDirectory).Select(f => f.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>The path of a picture, or null if it hasn't been added. Small ones are for the board and tokens.</summary>
    public string? Find(string name, bool small = false)
    {
        string file = small ? $"{name}-s.webp" : $"{name}.webp";
        return _files.Contains(file) ? $"{Folder}/{file}" : null;
    }

    /// <summary>How large a picture is, for the loading bar.</summary>
    public long SizeOf(string path) => environment.WebRootFileProvider.GetFileInfo(path) is { Exists: true } file ? file.Length : 0;

    /// <summary>The cut-out picture of a place that stands on the map, or null if it hasn't been made.</summary>
    public string? FindOnMap(string name) => _files.Contains($"{name}-m.webp") ? $"{Folder}/{name}-m.webp" : null;

    static readonly string?[] BySpace =
    [
        "corner-court", "pass-tong", "city-changan", "card-back", "city-tianshui", "city-longxi", "city-wuwei", "space-levy", "city-hanzhong",
        "corner-dungeon", "pass-jiange", "city-chengdu", "city-yongchang", "city-jianning", "city-jiangzhou", "event-back", "city-xiangyang", "city-jiangling",
        "corner-huarong", "city-changsha", "pass-chibi", "city-chaisang", "city-kuaiji", "city-jianye", "city-xiapi", "card-back", "city-nanpi",
        "city-beiping", "corner-garden", "city-ye", "pass-hulao", "city-xuchang", "city-wancheng", "works-iron", "works-salt", "city-luoyang",
    ];

    public static string NameOf(int space) => BySpace[space]!;
    public static string NameOf(TkBuilding building) => "building-" + building.ToString().ToLowerInvariant();
    public static string NameOf(TkLord lord) => "lord-" + lord.ToString().ToLowerInvariant();
    public static string NameOf(TkCard card) => "card-" + card.ToString().ToLowerInvariant();
    public static string NameOf(TkEvent e) => "event-" + e.ToString().ToLowerInvariant();
}
