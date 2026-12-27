// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

internal static class GameResets
{
    private const int DailyHour = 15;
    private const int WeeklyHour = 8;
    private const int SupplyHour = 20;

    // 15:00 UTC, every day.
    internal static DateTime NextDaily(DateTime utcNow) => NextAt(DailyHour, utcNow);

    // 20:00 UTC, every day, for the missions of the Grand Companies.
    internal static DateTime NextSupply(DateTime utcNow) => NextAt(SupplyHour, utcNow);

    private static DateTime NextAt(int hour, DateTime utcNow)
    {
        DateTime today = utcNow.Date.AddHours(hour);
        return utcNow < today ? today : today.AddDays(1);
    }

    // 08:00 UTC, every Tuesday.
    internal static DateTime NextWeekly(DateTime utcNow)
    {
        DateTime tuesday = utcNow.Date.AddDays(((int)DayOfWeek.Tuesday - (int)utcNow.DayOfWeek + 7) % 7).AddHours(WeeklyHour);
        return utcNow < tuesday ? tuesday : tuesday.AddDays(7);
    }

    // A few minutes later, so the game has the new allowances.
    internal static DateTime DailyLocal => NextDaily(DateTime.UtcNow).ToLocalTime().AddMinutes(5);
    internal static DateTime SupplyLocal => NextSupply(DateTime.UtcNow).ToLocalTime().AddMinutes(5);
    internal static DateTime WeeklyLocal => NextWeekly(DateTime.UtcNow).ToLocalTime().AddMinutes(5);
}
