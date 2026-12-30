using System.Globalization;
using GameWeb.Games.NewYear;
using Microsoft.Extensions.Localization;

namespace GameWeb.Localization;

/// <summary>Chinese New Year words in the viewer's language: the year's animal, dates and the countdown.</summary>
public sealed class NewYearText(IStringLocalizer<SharedResource> l)
{
    public string YearName(ChineseNewYear year) => year.Animal switch
    {
        0 => l["Year of the Rat"],
        1 => l["Year of the Ox"],
        2 => l["Year of the Tiger"],
        3 => l["Year of the Rabbit"],
        4 => l["Year of the Dragon"],
        5 => l["Year of the Snake"],
        6 => l["Year of the Horse"],
        7 => l["Year of the Goat"],
        8 => l["Year of the Monkey"],
        9 => l["Year of the Rooster"],
        10 => l["Year of the Dog"],
        _ => l["Year of the Pig"],
    };

    /// <summary>The animal as one character, for a lantern.</summary>
    public static char AnimalCharacter(ChineseNewYear year) =>
        (Languages.Current == Script.Simplified ? "鼠牛虎兔龙蛇马羊猴鸡狗猪" : "鼠牛虎兔龍蛇馬羊猴雞狗豬")[year.Animal];

    /// <summary>"6 February 2027" or "2027年2月6日".</summary>
    public static string Date(DateOnly date) => Languages.IsChinese
        ? $"{date.Year}年{date.Month}月{date.Day}日"
        : date.ToString("d MMMM yyyy", CultureInfo.InvariantCulture);

    /// <summary>"Saturday 6 February" or "2月6日 星期六".</summary>
    public static string DayAndDate(DateOnly date) => Languages.IsChinese
        ? $"{date.Month}月{date.Day}日 星期{"日一二三四五六"[(int)date.DayOfWeek]}"
        : date.ToString("dddd d MMMM", CultureInfo.InvariantCulture);

    /// <summary>How long to go, or which day of the festival it is.</summary>
    public string Countdown(ChineseNewYear year) => year switch
    {
        { DaysToGo: 1 } => l["Chinese New Year's Eve is today"],
        { IsOn: false } => l["{0} days to go", year.DaysToGo],
        { Day: ChineseNewYear.Days } => l["The Lantern Festival is today"],
        _ => l["Day {0} of the New Year", year.Day],
    };
}
