// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class TimeUseTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Shares_AddUpAndSort()
    {
        TimeUse use = new();
        for (int i = 0; i <= 10; i++)
            use.Add(Start.AddSeconds(i), new() { Moves = i <= 7 }, "Interact.Task");

        Assert.Equal([(ETimeUse.Travel, 70), (ETimeUse.Waiting, 30)], TimeUse.Shares(use.Total));
        Assert.Equal(TimeSpan.FromSeconds(3), use.Total.Waits["Interact.Task"]);
    }

    [Fact]
    public void Stays_CountEachTask()
    {
        TimeUse use = new();
        object first = new(), second = new();
        for (int i = 0; i <= 8; i++)
            use.Add(Start.AddSeconds(i), default, "a", i <= 5 ? first : second);

        Assert.Equal(new TimeUse.Stay(2, TimeSpan.FromSeconds(5)), use.Total.Stays!["a"]);
        Assert.EndsWith("a 0.1 min (2x, longest 5 s)", TimeUse.Describe(use.Total), StringComparison.Ordinal);
    }

    [Fact]
    public void LongBreak_IsLeftOut()
    {
        TimeUse use = new();
        use.Add(Start, default, "a");
        use.Add(Start.AddMinutes(20), default, "a");
        Assert.Empty(TimeUse.Shares(use.Total));
    }

    [Fact]
    public void Duty_CountsBeforeItsFights()
    {
        Assert.Equal(ETimeUse.Duties, TimeUse.Of(new() { InDuty = true, Fights = true, Moves = true }));
        Assert.Equal(ETimeUse.Retries, TimeUse.Of(new() { InDuty = true, Retries = true }));
    }
}
