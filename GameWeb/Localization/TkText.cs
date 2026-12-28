using GameWeb.Games.ThreeKingdoms;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>富甲三国 words in the viewer's language: places, cards, money and log lines.</summary>
public sealed class TkText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(TkLevel level) => level switch
    {
        TkLevel.Beginner => l["Beginner"],
        TkLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string Length(int rounds) => rounds == 0 ? l["To the end"] : l["{0}-round game", rounds];

    public static string Lord(TkLord lord) => TkContent.Lords[lord].Name.Current;
    public static string Card(TkCard card) => TkContent.Cards[card].Name.Current;
    public static string Event(TkEvent e) => TkContent.Events[e].Name.Current;
    public static string Stage(int stage) => TkContent.Stages[stage].Current;
    public static string Building(TkBuilding building) => TkContent.Buildings[(int)building].Current;
    /// <summary>One character for a building on the map: 市, 酒, 乐, 民.</summary>
    public static string BuildingGlyph(TkBuilding building) => (Languages.IsTraditional ? TkContent.Buildings[(int)building].Hant : TkContent.Buildings[(int)building].Hans)[..1];
    /// <summary>The style for a place's kingdom colour.</summary>
    public static string RealmClass(TkSpace s) => s.Province is { } p ? "realm-" + TkBoard.RealmOf(p).ToString().ToLowerInvariant() : "";
    /// <summary>What a building does in a city.</summary>
    public string BuildingEffect(TkSpace s, TkBuilding building) => building switch
    {
        TkBuilding.Market => l["Pays you {0} every month.", Money(s.MarketIncome)],
        TkBuilding.Tavern => l["Adds {0} to the toll here.", Money(s.TavernToll)],
        TkBuilding.MusicHouse => l["You draw a stratagem card when a rival stops here."],
        TkBuilding.Housing => l["The city counts as two for your rank and salary."],
        _ => "",
    };
    public static string Rank(int rank) => TkContent.Ranks[rank].Current;
    public static string Province(TkProvince p) => Languages.IsChinese ? TkContent.Provinces[p].Current : $"{TkContent.Provinces[p].Hans} {TkContent.Provinces[p].En}";
    public static string Chinese(TkSpace s) => Languages.IsTraditional ? s.Hant : s.Hans;
    /// <summary>许昌, or "许昌 Xuchang" for English readers.</summary>
    public static string Place(int space) => Languages.IsChinese ? Chinese(TkBoard.Spaces[space]) : $"{TkBoard.Spaces[space].Hans} {TkBoard.Spaces[space].Name}";

    public static string Shortcut(TkShortcut s) => Languages.IsTraditional ? s.Hant : Languages.IsChinese ? s.Hans : $"{s.Hans} {s.Name}";

    /// <summary>The month a round stands for: the first is the first month of 184, the year of the Yellow Turban revolt.</summary>
    public static (int Year, int Month) MonthOf(int round) => (184 + (round - 1) / 12, (round - 1) % 12 + 1);

    static readonly string[] MonthNames = ["正月", "二月", "三月", "四月", "五月", "六月", "七月", "八月", "九月", "十月", "十一月", "十二月"];

    /// <summary>184年三月 · 春, or "Spring 184, month 3".</summary>
    public static string Date(IStringLocalizer l, int round)
    {
        var (year, month) = MonthOf(Math.Max(1, round));
        int season = (month - 1) / 3;
        return Languages.IsChinese ? $"{year}年{MonthNames[month - 1]} · {"春夏秋冬"[season]}"
            : l["{0} {1}, month {2}", new[] { "Spring", "Summer", "Autumn", "Winter" }[season], year, month];
    }

    /// <summary>1 gold = 10 silver = 100 copper. Every amount in the rules is counted in copper.</summary>
    public static (int Gold, int Silver, int Copper) Split(int amount) => (amount / 100, amount / 10 % 10, amount % 10);

    /// <summary>"2 gold 5 silver".</summary>
    public string Money(int amount)
    {
        var (gold, silver, copper) = Split(Math.Abs(amount));
        var parts = new List<string>();
        if (gold > 0) parts.Add(l["{0} gold", gold]);
        if (silver > 0) parts.Add(l["{0} silver", silver]);
        if (copper > 0 || parts.Count == 0) parts.Add(l["{0} copper", copper]);
        return string.Join(Languages.IsChinese ? "" : " ", parts);
    }

    public string LogLine(TkLogEntry e, Func<int, string> name)
    {
        string who = e.Seat >= 0 ? name(e.Seat) : "";
        string To(int seat) => seat >= 0 ? name(seat) : l["the court"];
        return e.Kind switch
        {
            TkLogKind.Salary => l["{0} receives a salary of {1}.", who, Money(e.A)],
            TkLogKind.Rolled => l["{0} rolls {1} and {2}.", who, e.A, e.B],
            TkLogKind.Bought => l["{0} buys {1} for {2}.", who, Place(e.A), Money(e.B)],
            TkLogKind.Upgraded => l["{0} builds in {1}: {2}.", who, Place(e.A), Stage(e.B)],
            TkLogKind.Constructed => l["{0} builds in {1}: {2}.", who, Place(e.A), Building((TkBuilding)e.B)],
            TkLogKind.Markets => l["{0}'s markets bring in {1}.", who, Money(e.A)],
            TkLogKind.MusicCard => l["{0} hears news at the music house in {1} and draws a stratagem card.", who, Place(e.A)],
            TkLogKind.TookOver => l["{0} wins {1} over from {2} for {3}.", who, Place(e.A), To(e.B), Money(e.C)],
            TkLogKind.TradeOffered => l["{0} offers {1} a deal: {2} for {3}.", who, To(e.A), Goods(e.Trade!, e.Trade!.From), Goods(e.Trade, e.Trade.To)],
            TkLogKind.Traded => l["{0} agrees. {1} gets {2}; {0} gets {3}.", who, To(e.A), Goods(e.Trade!, e.Trade!.To), Goods(e.Trade, e.Trade.From)],
            TkLogKind.TradeRefused => l["{0} says no to {1}'s offer.", who, To(e.A)],
            TkLogKind.Toll => l["{0} pays {1} a toll of {2} at {3}.", who, To(e.A), Money(e.C), Place(e.B)],
            TkLogKind.TollFree => l["{0} pays no toll at {1}.", who, Place(e.B)],
            TkLogKind.Levy => l["{0} pays the levy: {1}.", who, Money(e.C)],
            TkLogKind.LevyFree => l["{0} doesn't pay the levy.", who],
            TkLogKind.Audience => l["{0} has an audience with the Emperor and receives {1}.", who, Money(e.A)],
            TkLogKind.ToDungeon => l["{0} is thrown into the Dungeon.", who],
            TkLogKind.LeftDungeon => l["{0} leaves the Dungeon.", who],
            TkLogKind.StaysInDungeon => l["{0} stays in the Dungeon.", who],
            TkLogKind.Shortcut => l["{0} takes a shortcut: {1}.", who, Shortcut(TkBoard.Shortcuts.First(s => s.From == e.A))],
            TkLogKind.Bail => l["{0} pays {1} to leave the Dungeon.", who, Money(e.C)],
            TkLogKind.DrewCard => l["{0} draws a stratagem card.", who],
            TkLogKind.PlayedCard => PlayedLine((TkCard)e.A, e.B, who, name),
            TkLogKind.Event => l["{0} draws an event: {1}.", who, Event((TkEvent)e.A)],
            TkLogKind.Paid => l["{0} pays {1}.", who, Money(e.C)],
            TkLogKind.Received => l["{0} receives {1}.", who, Money(e.A)],
            TkLogKind.Mortgaged => l["{0} mortgages {1} for {2}.", who, Place(e.A), Money(e.B)],
            TkLogKind.Redeemed => l["{0} buys back {1} for {2}.", who, Place(e.A), Money(e.B)],
            TkLogKind.SoldUpgrade => l["{0} sells an upgrade in {1} for {2}.", who, Place(e.A), Money(e.B)],
            TkLogKind.CityLost => l["{0}'s city {1} drops to: {2}.", who, Place(e.A), Stage(e.B)],
            TkLogKind.Bankrupt => l["{0} is bankrupt and out of the game.", who],
            TkLogKind.Resigned => l["{0} resigns.", who],
            _ => "",
        };
    }

    public string AwardName(TkAwardKind kind) => kind switch
    {
        TkAwardKind.Tolls => l["Lord of the tolls"],
        TkAwardKind.BestCity => l["Best city"],
        TkAwardKind.BiggestToll => l["Biggest toll"],
        TkAwardKind.Builder => l["Master builder"],
        TkAwardKind.Dealer => l["Best negotiator"],
        TkAwardKind.Strategist => l["Great strategist"],
        _ => l["Best known in the Dungeon"],
    };

    /// <summary>What an award was given for.</summary>
    public string AwardText(TkAward a, Func<int, string> name) => a.Kind switch
    {
        TkAwardKind.Tolls => l["Collected {0}", Money(a.Amount)],
        TkAwardKind.BestCity => l["{0} brought in {1}", Place(a.Space), Money(a.Amount)],
        TkAwardKind.BiggestToll => l["{0} from {1} at {2}", Money(a.Amount), name(a.Other), Place(a.Space)],
        TkAwardKind.Builder => l["Built {0} times", a.Amount],
        TkAwardKind.Dealer => l["Made {0} deals", a.Amount],
        TkAwardKind.Strategist => l["Played {0} stratagem cards", a.Amount],
        _ => l["Sent there {0} times", a.Amount],
    };

    /// <summary>What a lord hands over in a deal: "许昌, 宛城, 2 gold".</summary>
    string Goods(TkTrade t, int giver)
    {
        var parts = t.GivenBy(giver).Select(Place).ToList();
        if (t.PaidBy(giver) is var money and > 0) parts.Add(Money(money));
        return string.Join(Languages.IsChinese ? "、" : ", ", parts);
    }

    string PlayedLine(TkCard card, int target, string who, Func<int, string> name) => TkCards.TargetOf(card) switch
    {
        TkTarget.Rival => l["{0} plays {1} on {2}.", who, Card(card), name(target)],
        TkTarget.RivalCity => l["{0} plays {1} on {2}.", who, Card(card), Place(target)],
        TkTarget.Province => l["{0} plays {1} on {2}.", who, Card(card), Province((TkProvince)target)],
        _ => l["{0} plays {1}.", who, Card(card)],
    };
}
