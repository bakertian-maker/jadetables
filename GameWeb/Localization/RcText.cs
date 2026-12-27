using GameWeb.Games.Riichi;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Riichi words in the viewer's language: yaku, limits, draws, levels and log lines.</summary>
public sealed class RcText(IStringLocalizer<SharedResource> l, GameText t)
{
    public string LevelName(RcLevel level) => level switch
    {
        RcLevel.Beginner => l["Beginner"],
        RcLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    /// <summary>Chinese characters in Chinese; in English the plain name (the romaji is shown beside it).</summary>
    public static string YakuName(RcYaku y) => Languages.Current switch
    {
        Script.Simplified => y.Hans,
        Script.Traditional => y.Hant,
        _ => y.Name,
    };

    public string LimitName(RcLimit limit) => limit switch
    {
        RcLimit.Mangan => l["Mangan"],
        RcLimit.Haneman => l["Haneman"],
        RcLimit.Baiman => l["Baiman"],
        RcLimit.Sanbaiman => l["Sanbaiman"],
        RcLimit.CountedYakuman => l["Counted yakuman"],
        RcLimit.Yakuman => l["Yakuman"],
        _ => "",
    };

    public string DrawName(RcDrawKind kind) => kind switch
    {
        RcDrawKind.Exhaustive => l["Exhaustive draw: the wall ran out"],
        RcDrawKind.NineTerminals => l["Abortive draw: nine different terminals and honours"],
        RcDrawKind.FourWinds => l["Abortive draw: four of the same wind discarded"],
        RcDrawKind.FourRiichi => l["Abortive draw: all four players in riichi"],
        RcDrawKind.FourKongs => l["Abortive draw: four kans by different players"],
        _ => "",
    };

    /// <summary>"East 1", "South 3 · 2 honba".</summary>
    public string HandLabel(int roundWind, int dealerNumber, int honba) =>
        honba > 0 ? l["{0} {1} · {2} honba", t.WindName(roundWind), dealerNumber, honba] : l["{0} {1}", t.WindName(roundWind), dealerNumber];

    public string LogLine(RcLogEntry e, Func<int, string> name) => e.Kind switch
    {
        RcLogKind.HandStart => l["New hand: {0} deals.", name(e.Seat)],
        RcLogKind.Riichi => l["{0} declared riichi.", name(e.Seat)],
        RcLogKind.Chi => l["{0} called chi on {1}.", name(e.Seat), t.TileName(RcTiles.Kind(e.Tile))],
        RcLogKind.Pon => l["{0} called pon on {1}.", name(e.Seat), t.TileName(RcTiles.Kind(e.Tile))],
        RcLogKind.Kong => l["{0} called kan on {1}.", name(e.Seat), t.TileName(RcTiles.Kind(e.Tile))],
        RcLogKind.ConcealedKong => l["{0} declared a concealed kan.", name(e.Seat)],
        RcLogKind.AddKong => l["{0} added to a pon to make a kan.", name(e.Seat)],
        RcLogKind.Tsumo => l["{0} won by tsumo: {1} points.", name(e.Seat), e.Value],
        RcLogKind.Ron => l["{0} won by ron on {1}'s discard: {2} points.", name(e.Seat), name(e.Other), e.Value],
        RcLogKind.Exhaustive => l["The wall ran out: exhaustive draw."],
        RcLogKind.Abortive => l["The hand was abandoned (abortive draw)."],
        RcLogKind.MatchOver => l["The match is over."],
        _ => "",
    };
}
