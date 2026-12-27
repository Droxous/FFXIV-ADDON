// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Questionable.Controller.Steps;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Shared;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class NavigationSwapTests
{
    [Theory]
    [InlineData(true, true, true, false, true)]
    [InlineData(false, true, true, false, false)]
    [InlineData(true, false, true, true, false)]
    // Nothing to switch to.
    [InlineData(true, true, false, false, false)]
    // WahTools already sees the original.
    [InlineData(true, true, true, true, false)]
    public void Fork_IsSwappedForFishing(bool fishes, bool fork, bool installed, bool original, bool expected) =>
        Assert.Equal(expected, NavigationSwap.NeedsOriginal(fishes, fork, installed, original));

    [Fact]
    public void MoreFishing_KeepsOriginal()
    {
        ITask fish = new Fish.Task(Quest: null, GatheredItem: null, []);
        ITask other = new WaitAtEnd.WaitDelay();

        Assert.False(NavigationSwap.GivesBack([]));
        Assert.False(NavigationSwap.GivesBack([other, fish]));
        Assert.False(NavigationSwap.GivesBack([new OceanStep.Task(default)]));
        Assert.True(NavigationSwap.GivesBack([other]));
    }
}
