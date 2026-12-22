using GameWeb.Games.Gomoku;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Gomoku words in the viewer's language: colours, levels, how a game ended.</summary>
public sealed class GmText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(GmLevel level) => level switch
    {
        GmLevel.Beginner => l["Beginner"],
        GmLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    /// <summary>Black / White, or 黑棋 / 白棋.</summary>
    public static string SideName(GmSide side) => Languages.IsChinese
        ? (side == GmSide.Black ? "黑棋" : "白棋")
        : (side == GmSide.Black ? "Black" : "White");

    public string EndText(GmSide? winner, GmEnd end, Func<GmSide, string> name) => end switch
    {
        GmEnd.Five => l["{0} made five in a row.", name(winner!.Value)],
        GmEnd.Resigned => l["{0} resigned.", name(GmGame.Other(winner!.Value))],
        GmEnd.BoardFull => l["The board is full with no five: a draw."],
        _ => "",
    };
}
