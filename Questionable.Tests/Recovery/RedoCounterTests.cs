// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class RedoCounterTests
{
    private static readonly QuestId Quest = new(1);
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);

    [Fact]
    public void SameStep_StopsAfterTooMany()
    {
        RedoCounter counter = new();
        for (int i = 0; i < RedoCounter.MaxTimes; i++)
            Assert.False(counter.Add(Quest, 1, 2, Now.AddSeconds(i)));
        Assert.True(counter.Add(Quest, 1, 2, Now.AddMinutes(1)));
        Assert.False(counter.Add(Quest, 1, 2, Now.AddMinutes(1)));
    }

    [Fact]
    public void OtherStep_StartsCountingAgain()
    {
        RedoCounter counter = new();
        for (int i = 0; i < RedoCounter.MaxTimes; i++)
            counter.Add(Quest, 1, 2, Now);
        Assert.False(counter.Add(Quest, 1, 3, Now));
        Assert.False(counter.Add(Quest, 1, 2, Now));
    }

    [Fact]
    public void SlowRetries_NeverStop()
    {
        RedoCounter counter = new();
        for (int i = 0; i < 100; i++)
            Assert.False(counter.Add(Quest, 1, 2, Now.AddMinutes(i * 5)));
    }
}
