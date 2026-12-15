using GameWeb.Games.BigTwo;
using Microsoft.Extensions.Localization;
using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Localization;

/// <summary>Big Two words in the viewer's language: plays, levels, log lines.</summary>
public sealed class BtText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(BtLevel level) => level switch
    {
        BtLevel.Beginner => l["Beginner"],
        BtLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string KindName(BtKind kind) => kind switch
    {
        BtKind.Single => l["Single"],
        BtKind.Pair => l["Pair"],
        BtKind.Triple => l["Three of a kind"],
        BtKind.Straight => l["Straight"],
        BtKind.Flush => l["Flush"],
        // Big Two players say 葫芦 / 葫蘆 for a full house (other card games here use 三带二).
        BtKind.FullHouse => Languages.Current switch { Script.Simplified => "葫芦", Script.Traditional => "葫蘆", _ => l["Full house"] },
        BtKind.FourOfAKind => l["Four of a kind"],
        _ => l["Straight flush"],
    };

    /// <summary>"10♠", "2♦".</summary>
    public static string CardShort(int card) => DdzCards.RankLabel(card) + DdzCards.SuitSymbol(card);

    public string PlayText(BtCombo c) =>
        KindName(c.Kind) + " " + string.Join(" ", c.Cards.OrderBy(BtCards.Power).Select(CardShort));

    public string LogLine(BtLogEntry e, Func<int, string> name) => e.Kind switch
    {
        BtLogKind.DealStart => l["Deal {0}: {1} leads.", e.Value, name(e.Seat)],
        BtLogKind.Play => l["{0}: {1}", name(e.Seat), PlayText(e.Combo!)],
        BtLogKind.Pass => l["{0} passed.", name(e.Seat)],
        BtLogKind.LastCard => l["{0} has one card left!", name(e.Seat)],
        BtLogKind.DealWon => l["{0} wins the deal and collects {1}.", name(e.Seat), e.Value],
        _ => "",
    };
}
