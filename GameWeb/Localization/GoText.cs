using GameWeb.Games.Go;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Go words in the viewer's language: colours, levels, how a game ended.</summary>
public sealed class GoText(IStringLocalizer<SharedResource> l)
{
    public string LevelName(GoLevel level) => level switch
    {
        GoLevel.Beginner => l["Beginner"],
        GoLevel.Medium => l["Medium"],
        _ => l["Difficult"],
    };

    /// <summary>Black / White, or 黑棋 / 白棋.</summary>
    public static string SideName(GoSide side) => Languages.IsChinese
        ? (side == GoSide.Black ? "黑棋" : "白棋")
        : (side == GoSide.Black ? "Black" : "White");

    /// <summary>The pass button: in Go it's 停一手, not the card games' 過 / 不要.</summary>
    public static string PassLabel => Languages.IsChinese ? "停一手" : "Pass";

    /// <summary>"6.5" without a trailing ".0" for whole numbers.</summary>
    public static string Points(double value) => Math.Abs(value).ToString("0.#", System.Globalization.CultureInfo.InvariantCulture);

    public string EndText(GoSide? winner, GoEnd end, GoScore? score, Func<GoSide, string> name) => end switch
    {
        GoEnd.Resigned => l["{0} resigned.", name(GoGame.Other(winner!.Value))],
        GoEnd.Score when score is not null => l["{0} wins by {1} points.", name(winner!.Value), Points(score.Margin)],
        _ => "",
    };
}
