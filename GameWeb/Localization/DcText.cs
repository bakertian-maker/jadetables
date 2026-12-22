using GameWeb.Games.DarkChess;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Dark Chess words in the viewer's language: levels and how a game ended. Pieces come from <see cref="XqText"/>.</summary>
public sealed class DcText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(DcLevel level) => level switch
    {
        DcLevel.Beginner => l["Beginner"],
        DcLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    public string EndText(int? winner, DcEnd end, Func<int, string> name) => end switch
    {
        DcEnd.AllCaptured => l["{0} captured every enemy piece.", name(winner!.Value)],
        DcEnd.NoMoves => l["{0} has no move left.", name(1 - winner!.Value)],
        DcEnd.Resigned => l["{0} resigned.", name(1 - winner!.Value)],
        DcEnd.Repetition => l["The same position came up three times: a draw."],
        DcEnd.NoProgress => l["25 moves each with nothing captured or turned over: a draw."],
        _ => "",
    };
}
