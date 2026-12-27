// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class FishGoalTests
{
    [Theory]
    [InlineData(0, 99, FishGoal.Batch)]
    [InlineData(95, 99, 99)]
    [InlineData(20, 99, 20 + FishGoal.Batch)]
    public void Until_CatchesFewAtATime(int have, int wanted, int expected) => Assert.Equal(expected, FishGoal.Until(have, wanted));
}
