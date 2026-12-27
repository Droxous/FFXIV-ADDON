// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class PlanScheduleTests
{
    [Theory]
    [InlineData(1, 27)]
    [InlineData(3, 28)]
    public void SetTime_TodayOrTomorrow(int hour, int day) =>
        Assert.Equal(new DateTime(2026, 12, day, 2, 30, 0, DateTimeKind.Local),
            PlanSchedule.NextAfter(new(2026, 12, 27, hour, 0, 0, DateTimeKind.Local), atReset: false, minute: 150));

    [Fact]
    public void Reset_FollowsTheGame()
    {
        DateTime from = new DateTime(2026, 12, 27, 14, 0, 0, DateTimeKind.Utc).ToLocalTime();
        DateTime first = PlanSchedule.NextAfter(from, atReset: true, minute: 0);

        Assert.Equal(new DateTime(2026, 12, 27, 15, 5, 0, DateTimeKind.Utc), first.ToUniversalTime());
        Assert.Equal(first.AddDays(1), PlanSchedule.NextAfter(first, atReset: true, minute: 0));
    }
}
