using GameWeb.Games.RunFast;
using Microsoft.Extensions.Localization;
using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Localization;

/// <summary>Run Fast words in the viewer's language: plays, levels, log lines.</summary>
public sealed class RfText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(RfLevel level) => level switch
    {
        RfLevel.Beginner => l["Beginner"],
        RfLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string ComboName(RfCombo c) => c.Kind switch
    {
        RfKind.Single => l["Single"],
        RfKind.Pair => l["Pair"],
        RfKind.PairRun => l["{0} pairs in a row", c.Length],
        RfKind.Straight => l["Straight of {0}", c.Length],
        RfKind.TripleWithTwo => l["Three with two"],
        RfKind.Plane => l["Plane"],
        _ => l["Bomb"],
    };

    public static string CardShort(int card) => DdzCards.RankLabel(card) + DdzCards.SuitSymbol(card);

    public string PlayText(RfCombo c) => ComboName(c) + " " + string.Join(" ", c.Cards.OrderBy(x => x).Select(CardShort));

    public string LogLine(RfLogEntry e, Func<int, string> name) => e.Kind switch
    {
        RfLogKind.DealStart => l["Deal {0}: {1} leads.", e.Value, name(e.Seat)],
        RfLogKind.Play => l["{0}: {1}", name(e.Seat), PlayText(e.Combo!)],
        RfLogKind.Pass => l["{0} passed.", name(e.Seat)],
        RfLogKind.OneCard => l["{0} has one card left!", name(e.Seat)],
        RfLogKind.Bomb => l["{0}'s bomb wins the trick: {1} points.", name(e.Seat), e.Value],
        RfLogKind.DealWon => l["{0} wins the deal and collects {1}.", name(e.Seat), e.Value],
        _ => "",
    };
}
