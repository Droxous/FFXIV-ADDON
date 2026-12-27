// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Questionable.Controller.Recovery;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class SafetyNetTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Timer_StartsOverAfterABreak()
    {
        SafetyNet.Timer timer = new();

        Assert.Equal(TimeSpan.Zero, timer.Update(active: true, Now));
        Assert.Equal(TimeSpan.FromSeconds(9), timer.Update(active: true, Now.AddSeconds(9)));
        Assert.Equal(TimeSpan.Zero, timer.Update(active: false, Now.AddSeconds(10)));
        Assert.Equal(TimeSpan.Zero, timer.Update(active: true, Now.AddSeconds(20)));
    }

    [Fact]
    public void WaitingTasks_LetItFightBack()
    {
        Assert.True(SafetyNet.IsIdleTask(null));
        Assert.True(SafetyNet.IsIdleTask(new WaitCondition.Task(() => false, "test")));
        Assert.True(SafetyNet.IsIdleTask(new WaitAtEnd.WaitDelay()));
        Assert.False(SafetyNet.IsIdleTask(new MountStep.UnmountTask()));
        Assert.False(SafetyNet.IsIdleTask(new Combat.Recheck()));
    }

    [Theory]
    [InlineData(null, false)]
    [InlineData(5, false)]
    [InlineData(7, true)]
    public void Login_IsTriedForSomeHours(int? hoursOut, bool gaveUp) =>
        Assert.Equal(gaveUp, Reconnect.HasGivenUp(hoursOut is { } hours ? Now.AddHours(-hours) : null, 6, Now));
}
