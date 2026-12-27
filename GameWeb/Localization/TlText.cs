using GameWeb.Games.TienLen;
using Microsoft.Extensions.Localization;
using DdzCards = GameWeb.Games.DouDizhu.Cards;

namespace GameWeb.Localization;

/// <summary>Tiến lên words in the viewer's language: plays, levels, log lines.</summary>
public sealed class TlText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(TlLevel level) => level switch
    {
        TlLevel.Beginner => l["Beginner"],
        TlLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    /// <summary>"Straight of 5", "3 pairs in a row (bomb)", "Four of a kind (bomb)"…</summary>
    public string ComboName(TlCombo c) => c.Kind switch
    {
        TlKind.Single => l["Single"],
        TlKind.Pair => l["Pair"],
        TlKind.Triple => l["Three of a kind"],
        TlKind.Quad => l["Four of a kind (bomb)"],
        TlKind.Straight => l["Straight of {0}", c.Length],
        _ => c.IsBomb ? l["{0} pairs in a row (bomb)", c.Length] : l["{0} pairs in a row", c.Length],
    };

    public string InstantName(TlInstant i) => i switch
    {
        TlInstant.FourTwos => l["Four 2s"],
        TlInstant.Dragon => l["A dragon (every rank from 3 to A)"],
        TlInstant.SixPairs => l["Six pairs in hand"],
        TlInstant.FivePairRun => l["Five pairs in a row"],
        _ => "",
    };

    public static string CardShort(int card) => DdzCards.RankLabel(card) + DdzCards.SuitSymbol(card);

    public string PlayText(TlCombo c) =>
        ComboName(c) + " " + string.Join(" ", c.Cards.OrderBy(TlCards.Power).Select(CardShort));

    public string LogLine(TlLogEntry e, Func<int, string> name) => e.Kind switch
    {
        TlLogKind.DealStart => l["Deal {0}: {1} leads.", e.Value, name(e.Seat)],
        TlLogKind.Play => l["{0}: {1}", name(e.Seat), PlayText(e.Combo!)],
        TlLogKind.Pass => l["{0} passed.", name(e.Seat)],
        TlLogKind.Chop => l["{0} chopped {1} and collects {2}.", name(e.Seat), name(e.Other), e.Value],
        TlLogKind.Out => l["{0} is out in place {1}.", name(e.Seat), e.Value],
        TlLogKind.Frozen => l["{0} is frozen: no card played before the first player went out.", name(e.Seat)],
        TlLogKind.Instant => l["{0} wins on the spot: {1}.", name(e.Seat), InstantName((TlInstant)e.Value)],
        TlLogKind.DealOver => l["{0} wins the deal.", name(e.Seat)],
        _ => "",
    };
}
