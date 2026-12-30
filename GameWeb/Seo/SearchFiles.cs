using System.Text;
using System.Xml.Linq;
using GameWeb.Data;
using GameWeb.Games.Archive;
using GameWeb.Localization;

namespace GameWeb.Seo;

/// <summary>
/// robots.txt and sitemap.xml for search engines. Only the public pages are listed; game rooms are
/// private (anyone with the link can join) and are kept out of search results.
/// </summary>
public static class SearchFiles
{
    /// <summary>Public pages, in the order search engines should see them.</summary>
    public static readonly string[] Pages = ["/", "/mahjong", "/mahjong/rules", "/mahjong-solitaire", "/mahjong-solitaire/rules", "/xiangqi", "/xiangqi/rules", "/xiangqi-puzzle", "/xiangqi-classics", "/three-kingdoms", "/three-kingdoms/rules", "/doudizhu", "/doudizhu/rules", "/taiwanese-mahjong", "/taiwanese-mahjong/rules", "/riichi-mahjong", "/riichi-mahjong/rules", "/sichuan", "/sichuan/rules", "/junqi", "/junqi/rules", "/gomoku", "/gomoku/rules", "/go", "/go/rules", "/dark-chess", "/dark-chess/rules", "/jungle-chess", "/jungle-chess/rules", "/chinese-checkers", "/chinese-checkers/rules", "/guandan", "/guandan/rules", "/big-two", "/big-two/rules", "/tien-len", "/tien-len/rules", "/tractor", "/tractor/rules", "/run-fast", "/run-fast/rules", "/junqi-4", "/junqi-4/rules", "/chinese-poker", "/chinese-poker/rules", "/chinese-new-year", "/leaderboard", "/leaderboard/junqi", "/leaderboard/gomoku", "/leaderboard/dark-chess", "/leaderboard/jungle-chess", "/leaderboard/chinese-checkers", "/privacy"];

    static readonly IReadOnlyDictionary<string, GameType> Leaderboards = new Dictionary<string, GameType>
    {
        ["/leaderboard"] = GameType.Xiangqi,
        ["/leaderboard/junqi"] = GameType.Junqi,
        ["/leaderboard/gomoku"] = GameType.Gomoku,
        ["/leaderboard/dark-chess"] = GameType.DarkChess,
        ["/leaderboard/jungle-chess"] = GameType.Jungle,
        ["/leaderboard/chinese-checkers"] = GameType.Checkers
    };

    /// <summary>Paths crawlers should skip, in every language: private rooms, Blazor's connection, the error page.</summary>
    static readonly string[] BlockedInEachLanguage = ["/mahjong/room/", "/xiangqi/room/", "/three-kingdoms/room/", "/doudizhu/room/", "/taiwanese-mahjong/room/", "/riichi-mahjong/room/", "/sichuan/room/", "/junqi/room/", "/gomoku/room/", "/go/room/", "/dark-chess/room/", "/jungle-chess/room/", "/chinese-checkers/room/", "/guandan/room/", "/big-two/room/", "/tien-len/room/", "/tractor/room/", "/run-fast/room/", "/junqi-4/room/", "/chinese-poker/room/", "/_blazor", "/Error"];

    /// <summary>Paths crawlers should skip: the above under each language prefix, and the language switch.</summary>
    public static readonly string[] Blocked =
        [.. Languages.Supported.SelectMany(c => BlockedInEachLanguage.Select(p => LanguagePaths.PrefixFor(c) + p)), "/culture/"];

    /// <summary>hreflang codes for each language version: by script, so Chinese readers anywhere get the right one.</summary>
    public static readonly (string Culture, string HrefLang)[] HrefLangs =
    [
        (Languages.English, "en"),
        (Languages.SimplifiedChinese, "zh-Hans"),
        (Languages.TraditionalChinese, "zh-Hant"),
    ];

    /// <summary>The full address of a page in a language: https://www.jadetables.com/zh-hk/xiangqi.</summary>
    public static string Address(string baseUrl, string culture, string page)
    {
        var prefix = LanguagePaths.PrefixFor(culture);
        return baseUrl + (prefix.Length > 0 && page == "/" ? prefix + "/" : prefix + page);
    }

    static readonly XNamespace Sm = "http://www.sitemaps.org/schemas/sitemap/0.9";
    static readonly XNamespace Xhtml = "http://www.w3.org/1999/xhtml";

    public static string RobotsTxt(string baseUrl)
    {
        var sb = new StringBuilder();
        sb.Append("User-agent: *\n");
        sb.Append("Allow: /\n");
        foreach (var path in Blocked) sb.Append("Disallow: ").Append(path).Append('\n');
        sb.Append('\n').Append("Sitemap: ").Append(baseUrl).Append("/sitemap.xml\n");
        return sb.ToString();
    }

    /// <summary>
    /// Every language version of every page as its own entry (/xiangqi, /zh-cn/xiangqi, /zh-hk/xiangqi),
    /// each listing all three versions as alternates and the English one as the default, as Google asks.
    /// </summary>
    public static string SitemapXml(string baseUrl, IReadOnlySet<GameType> populatedLeaderboards)
    {
        var indexable = Pages.Where(page => !Leaderboards.TryGetValue(page, out var game) || populatedLeaderboards.Contains(game));
        var urls = indexable.SelectMany(page => HrefLangs.Select(version =>
        {
            var url = new XElement(Sm + "url", new XElement(Sm + "loc", Address(baseUrl, version.Culture, page)));
            foreach (var (culture, hreflang) in HrefLangs)
                url.Add(Alternate(hreflang, Address(baseUrl, culture, page)));
            url.Add(Alternate("x-default", Address(baseUrl, Languages.English, page)));
            return url;
        }));
        var doc = new XDocument(new XDeclaration("1.0", "utf-8", null),
            new XElement(Sm + "urlset", new XAttribute(XNamespace.Xmlns + "xhtml", Xhtml), urls));
        using var writer = new Utf8StringWriter();
        doc.Save(writer);
        return writer.ToString();
    }

    static XElement Alternate(string hreflang, string href) =>
        new(Xhtml + "link", new XAttribute("rel", "alternate"), new XAttribute("hreflang", hreflang), new XAttribute("href", href));

    /// <summary>The site's address: Site:BaseUrl from settings, or the address of this request.</summary>
    public static string BaseUrl(IConfiguration config, HttpRequest request) =>
        (config["Site:BaseUrl"] is { Length: > 0 } configured ? configured : $"{request.Scheme}://{request.Host}").TrimEnd('/');

    public static void MapSearchFiles(this WebApplication app)
    {
        app.MapGet("/robots.txt", (IConfiguration config, HttpContext http) =>
        {
            http.Response.Headers.CacheControl = "public, max-age=86400";
            return Results.Text(RobotsTxt(BaseUrl(config, http.Request)), "text/plain; charset=utf-8");
        });
        app.MapGet("/sitemap.xml", async (IConfiguration config, HttpContext http) =>
        {
            var populated = new HashSet<GameType>();
            if (http.RequestServices.GetService<AccountStore>() is { } accounts)
            {
                foreach (var game in Leaderboards.Values)
                {
                    var rows = await accounts.LeaderboardAsync(game, AccountStore.LeaderboardPageSize, null, http.RequestAborted);
                    if (rows.Count > 0) populated.Add(game);
                }
            }
            http.Response.Headers.CacheControl = "public, max-age=60";
            return Results.Text(SitemapXml(BaseUrl(config, http.Request), populated), "application/xml; charset=utf-8");
        });
    }

    sealed class Utf8StringWriter : StringWriter
    {
        public override Encoding Encoding => Encoding.UTF8;
    }
}
