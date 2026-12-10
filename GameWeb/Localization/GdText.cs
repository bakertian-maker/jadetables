using GameWeb.Games.Guandan;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Guandan words in the viewer's language: plays, levels, finishing places, log lines.</summary>
public sealed class GdText(IStringLocalizer<SharedResource> l, DdzText d)
{
    public string LevelName(GdLevel level) => level switch
    {
        GdLevel.Beginner => l["Beginner"],
        GdLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string KindName(GdKind kind) => kind switch
    {
        GdKind.Single => l["Single"],
        GdKind.Pair => l["Pair"],
        GdKind.Triple => l["Three of a kind"],
        GdKind.FullHouse => l["Full house"],
        GdKind.Straight => l["Straight"],
        GdKind.Tube => l["Three pairs in a row"],
        GdKind.Plate => l["Two triples in a row"],
        GdKind.Bomb => l["Bomb"],
        GdKind.StraightFlush => l["Straight flush"],
        _ => l["Four jokers"],
    };

    /// <summary>The level as players say it: "2" … "10", "J", "Q", "K", "A".</summary>
    public static string LevelLabel(int level) => GdCards.Label(level);

    /// <summary>Finishing places: 头游 / 二游 / 三游 / 末游.</summary>
    public string PlaceName(int place) => Languages.Current switch
    {
        Script.Simplified => place switch { 1 => "头游", 2 => "二游", 3 => "三游", _ => "末游" },
        Script.Traditional => place switch { 1 => "頭游", 2 => "二游", 3 => "三游", _ => "末游" },
        _ => place switch { 1 => l["1st out"], 2 => l["2nd out"], 3 => l["3rd out"], _ => l["Last"] },
    };

    /// <summary>A card's name for logs and screen readers.</summary>
    public string CardName(int card) => d.CardName(GdCards.Face(card));

    public string CardShort(int card) => GdCards.IsJoker(card) ? d.JokerWord(GdCards.Face(card))
        : GdCards.Label(GdCards.Value(card)) + GameWeb.Games.DouDizhu.Cards.SuitSymbol(GdCards.Face(card));

    public string PlayText(GdCombo c, int level) =>
        KindName(c.Kind) + " " + string.Join(" ", GdCards.SortForDisplay(c.Cards, level).Select(CardShort));

    public string LogLine(GdLogEntry e, Func<int, string> name, int level) => e.Kind switch
    {
        GdLogKind.RoundStart => l["Round {0}: playing {1}.", e.Other, LevelLabel(e.Value)],
        GdLogKind.Tribute => l["{0} gave {1} to {2} as tribute.", name(e.Seat), CardShort(e.Card), name(e.Other)],
        GdLogKind.AntiTribute => l["The losers hold both big jokers: no tribute this round."],
        GdLogKind.Return => l["{0} gave {1} back to {2}.", name(e.Seat), CardShort(e.Card), name(e.Other)],
        GdLogKind.Play => l["{0}: {1}", name(e.Seat), PlayText(e.Combo!, level)],
        GdLogKind.Pass => l["{0} passed.", name(e.Seat)],
        GdLogKind.Out => l["{0} is out ({1}).", name(e.Seat), PlaceName(e.Value)],
        GdLogKind.PartnerLead => l["{0} leads for their partner.", name(e.Seat)],
        GdLogKind.RoundWon => l["{0}'s team wins the round and goes up {1}.", name(e.Seat), e.Value],
        _ => "",
    };
}
