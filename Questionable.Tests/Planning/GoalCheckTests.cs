using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class GoalCheckTests
{
    private static readonly DateTime Now = new(2026, 1, 1);

    [Fact]
    public void ShortBlock_IsSoon()
    {
        Assert.True(GoalCheck.Ready.IsSoon(Now));
        Assert.True(GoalCheck.Blocked("Full bags").IsSoon(Now));
        Assert.True(GoalCheck.Wait("Boat", Now.AddMinutes(10)).IsSoon(Now));
        Assert.False(GoalCheck.Wait("Boat", Now.AddHours(2)).IsSoon(Now));
        Assert.False(GoalCheck.Done().IsSoon(Now));
    }
}
