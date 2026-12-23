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

    /// <summary>The colour of the marbles that start in a point of the star.</summary>
    public string ColourName(int point) => point switch
    {
        0 => l["red"],
        1 => l["yellow"],
        2 => l["green"],
        3 => l["blue"],
        4 => l["purple"],
        _ => l["white"],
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
