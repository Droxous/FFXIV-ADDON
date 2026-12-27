// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class OceanBoatTests
{
    private static DateTime At(int hour, int minute) => new(2026, 1, 1, hour, minute, 0, DateTimeKind.Utc);

    [Theory]
    [InlineData(11, 0, 12)]
    [InlineData(12, 0, 12)]
    [InlineData(12, 10, 12)]
    // Too late to get there.
    [InlineData(12, 11, 14)]
    [InlineData(13, 59, 14)]
    public void Boat_LeavesEveryTwoHours(int hour, int minute, int boat) => Assert.Equal(At(boat, 0), OceanBoat.Next(At(hour, minute)));

    [Theory]
    [InlineData(11, 47, false)]
    [InlineData(11, 48, true)]
    [InlineData(12, 10, true)]
    [InlineData(12, 11, false)]
    public void Boat_IsDueAroundBoarding(int hour, int minute, bool expected) => Assert.Equal(expected, OceanBoat.IsDue(At(hour, minute)));

    // The wait ends exactly when the goal can go.
    [Fact]
    public void WaitEnd_IsDue() => Assert.True(OceanBoat.IsDue(OceanBoat.Next(At(12, 30)) - OceanBoat.Early));
}
