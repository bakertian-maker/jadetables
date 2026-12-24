using GameWeb.Games.Checkers;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Chinese Checkers words in the viewer's language: colours, levels and how a game ended.</summary>
public sealed class CcText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(CcLevel level) => level switch
    {
        CcLevel.Beginner => l["Beginner"],
        CcLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    /// <summary>A marble that starts in this point of the star, by its colour.</summary>
    public string MarbleName(int point) => point switch
    {
        0 => l["red marble"],
        1 => l["yellow marble"],
        2 => l["green marble"],
        3 => l["blue marble"],
        4 => l["purple marble"],
        _ => l["white marble"],
    };

    public string EndText(int? winner, CcEnd end, Func<int, string> name) => end switch
    {
        CcEnd.Home => l["{0} got all the way home.", name(winner!.Value)],
        CcEnd.Resigned => l["{0} resigned.", name(1 - winner!.Value)],
        CcEnd.MoveLimit when winner is int w => l["The game reached its move limit. {0} was closest to home.", name(w)],
        CcEnd.MoveLimit => l["The game reached its move limit with two players equally close."],
        _ => "",
    };
}
