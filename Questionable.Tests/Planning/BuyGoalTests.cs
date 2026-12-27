// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class BuyGoalTests
{
    [Theory]
    [InlineData(5, 100, 100, 5)]
    [InlineData(5, 3, 100, 3)]
    [InlineData(null, 30, 20, 20)]
    public void Amount_IsTheSmallest(int? missing, int affordable, int room, int expected) =>
        Assert.Equal(expected, BuyGoal.Amount(missing, affordable, room));

    [Fact]
    public void NearlyFull_IsFrom80Percent()
    {
        Assert.True(BuyGoal.IsNearlyFull(1600, 2000));
        Assert.False(BuyGoal.IsNearlyFull(1599, 2000));
        Assert.False(BuyGoal.IsNearlyFull(1_000_000, 0));
    }
}
