// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Questionable.Functions;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class HuntingLogTests
{
    [Theory]
    [InlineData(10_000, 0, 0, 10_001)]
    [InlineData(10_000, 4, 9, 10_050)]
    [InlineData(1_000_000, 1, 0, 1_000_011)]
    public void RowOf_CountsFromOne(uint first, byte rank, byte number, uint row) => Assert.Equal(row, HuntingLog.RowOf(first, rank, number));

    [Fact]
    public void KnownLevel_DecidesStrength()
    {
        Assert.True(HuntingLogGoal.IsStrongEnough(20, 153, 20));
        Assert.False(HuntingLogGoal.IsStrongEnough(19, 153, 20));
    }
}
