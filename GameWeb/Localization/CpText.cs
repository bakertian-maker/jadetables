using GameWeb.Games.ChinesePoker;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Chinese Poker words in the viewer's language: rows, hands, special hands, levels.</summary>
public sealed class CpText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(CpLevel level) => level switch
    {
        CpLevel.Beginner => l["Beginner"],
        CpLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string RowName(int row) => row switch
    {
        0 => l["Front"],
        1 => l["Middle"],
        _ => l["Back"],
    };

    public string KindName(CpKind kind) => kind switch
    {
        CpKind.HighCard => l["High card"],
        CpKind.Pair => l["Pair"],
        CpKind.TwoPairs => l["Two pairs"],
        // Poker words, where the other card games here say 三张 and 三带二.
        CpKind.Triple => Zh("三条", "三條") ?? l["Three of a kind"],
        CpKind.Straight => l["Straight"],
        CpKind.Flush => l["Flush"],
        CpKind.FullHouse => Zh("葫芦", "葫蘆") ?? l["Full house"],
        CpKind.FourOfAKind => l["Four of a kind"],
        _ => l["Straight flush"],
    };

    public string SpecialName(CpSpecial special) => special switch
    {
        CpSpecial.SixPairs => l["Six pairs"],
        CpSpecial.ThreeStraights => l["Three straights"],
        CpSpecial.ThreeFlushes => l["Three flushes"],
        CpSpecial.Dragon => l["Dragon"],
        CpSpecial.PureDragon => l["One-suit dragon"],
        _ => "",
    };

    static string? Zh(string simplified, string traditional) => Languages.Current switch
    {
        Script.Simplified => simplified,
        Script.Traditional => traditional,
        _ => null,
    };
}
