using GameWeb.Games.Tractor;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Tractor words in the viewer's language: suits, trumps, declarations, log lines.</summary>
public sealed class TrText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(TrLevel level) => level switch
    {
        TrLevel.Beginner => l["Beginner"],
        TrLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public static string SuitSymbol(int suit) => suit switch { 0 => "♠", 1 => "♥", 2 => "♣", 3 => "♦", _ => "" };
    public static bool IsRed(int suit) => suit is 1 or 3;

    /// <summary>"7♥", or "7 · no trumps".</summary>
    public string TrumpText(int level, int suit) =>
        suit >= 0 ? TrCards.LevelLabel(level) + SuitSymbol(suit) : l["{0} · no trumps", TrCards.LevelLabel(level)];

    public string DeclarationText(TrDeclaration d) => d.Strength switch
    {
        1 => l["one {0}", TrCards.LevelLabel(TrCards.Value(d.Cards[0])) + SuitSymbol(d.Suit)],
        2 => l["a pair of {0}", TrCards.LevelLabel(TrCards.Value(d.Cards[0])) + SuitSymbol(d.Suit)],
        3 => l["two small jokers (no trumps)"],
        _ => l["two big jokers (no trumps)"],
    };

    public static string Cards(IEnumerable<int> cards) => string.Join(" ", cards.Select(TrCards.Label));

    public string LogLine(TrLogEntry e, Func<int, string> name) => e.Kind switch
    {
        TrLogKind.DealStart => e.Seat >= 0 ? l["Deal {0}: {1} deals.", e.Value, name(e.Seat)] : l["Deal {0}: whoever declares trumps deals.", e.Value],
        TrLogKind.Declare => l["{0} declares {1}.", name(e.Seat), e.Suit >= 0 ? SuitSymbol(e.Suit) : l["no trumps"].Value],
        TrLogKind.NoDeclare => l["Nobody declared: the kitty picks {0}.", e.Suit >= 0 ? SuitSymbol(e.Suit) : l["no trumps"].Value],
        TrLogKind.Bury => l["{0} buried 8 cards.", name(e.Seat)],
        TrLogKind.Play => l["{0}: {1}", name(e.Seat), Cards(e.Cards!)],
        TrLogKind.ThrowFailed => l["{0} tried to lead {1} together, but it could be beaten.", name(e.Seat), Cards(e.Cards!)],
        TrLogKind.TrickWon => e.Value > 0 ? l["{0} wins the trick ({1} points).", name(e.Seat), e.Value] : l["{0} wins the trick.", name(e.Seat)],
        TrLogKind.DealOver => l["Deal over: the defenders took {0} points.", e.Value],
        _ => "",
    };
}
