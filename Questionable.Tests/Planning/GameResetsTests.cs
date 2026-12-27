// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Globalization;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class GameResetsTests
{
    private static DateTime Utc(string text) =>
        DateTime.Parse(text, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal);

    [Theory]
    [InlineData("2026-12-27 14:59", "2026-12-27 15:00")]
    [InlineData("2026-12-27 15:00", "2026-12-28 15:00")]
    public void Daily_IsAtThreePm(string now, string expected) => Assert.Equal(Utc(expected), GameResets.NextDaily(Utc(now)));

    [Theory]
    [InlineData("2026-12-27 19:59", "2026-12-27 20:00")]
    [InlineData("2026-12-27 20:00", "2026-12-28 20:00")]
    public void Supply_IsAtEightPm(string now, string expected) => Assert.Equal(Utc(expected), GameResets.NextSupply(Utc(now)));

    [Theory]
    [InlineData("2026-12-27 12:00", "2026-12-29 08:00")] // Sunday
    [InlineData("2026-12-29 07:59", "2026-12-29 08:00")]
    [InlineData("2026-12-29 08:00", "2027-01-05 08:00")]
    [InlineData("2026-12-30 08:00", "2027-01-05 08:00")]
    public void Weekly_IsOnTuesday(string now, string expected) => Assert.Equal(Utc(expected), GameResets.NextWeekly(Utc(now)));
}
