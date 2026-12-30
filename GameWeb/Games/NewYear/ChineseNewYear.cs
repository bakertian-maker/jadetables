using System.Globalization;

namespace GameWeb.Games.NewYear;

/// <summary>
/// Chinese New Year as seen on one day: the festival now on, or the next one. Dates come from the Chinese
/// calendar, so nothing here needs changing from one year to the next.
/// </summary>
/// <param name="Today">The date in China.</param>
/// <param name="FirstDay">New Year's Day: the first day of the first lunar month.</param>
public sealed record ChineseNewYear(DateOnly Today, DateOnly FirstDay)
{
    /// <summary>The festival ends on the fifteenth day, with the Lantern Festival.</summary>
    public const int Days = 15;
    /// <summary>How long before New Year's Day the home page starts to mention it.</summary>
    public const int NoticeDays = 28;

    static readonly ChineseLunisolarCalendar Calendar = new();

    /// <summary>The festival for this moment. It moves on to next year's once the Lantern Festival has passed.</summary>
    public static ChineseNewYear At(DateTime utc)
    {
        var today = DateOnly.FromDateTime(utc.AddHours(8));   // China and Hong Kong, all year round
        var first = FirstDayIn(today.Year);
        return new(today, today < first.AddDays(Days) ? first : FirstDayIn(today.Year + 1));
    }

    /// <summary>New Year's Day in a Western year: always between 21 January and 21 February.</summary>
    public static DateOnly FirstDayIn(int year) =>
        DateOnly.FromDateTime(Calendar.ToDateTime(year, 1, 1, 0, 0, 0, 0));

    public DateOnly Eve => FirstDay.AddDays(-1);
    public DateOnly LanternFestival => FirstDay.AddDays(Days - 1);

    /// <summary>Days still to go; 0 from New Year's Day on.</summary>
    public int DaysToGo => Math.Max(0, FirstDay.DayNumber - Today.DayNumber);
    /// <summary>1 on New Year's Day to 15 at the Lantern Festival; 0 before.</summary>
    public int Day => Math.Max(0, Today.DayNumber - FirstDay.DayNumber + 1);
    public bool IsOn => Day > 0;

    /// <summary>The home page mentions the festival from four weeks before until the Lantern Festival.</summary>
    public bool ShowOnHome => DaysToGo <= NoticeDays;

    /// <summary>The animal of the new year: 0 Rat, 1 Ox … 11 Pig.</summary>
    public int Animal => (FirstDay.Year - 4) % 12;
}
