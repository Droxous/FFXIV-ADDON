// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Data;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class TreasureMapsTests
{
    private static readonly TreasureMaps.Map[] Maps = [new(1, "", 40), new(2, "", 50), new(3, "", 50), new(4, "", 80)];

    [Theory]
    [InlineData(0, 90, 90, 4u)]
    [InlineData(0, 70, 90, 3u)]
    [InlineData(0, 90, 45, 1u)]
    [InlineData(2, 90, 90, 2u)]
    [InlineData(4, 70, 90, null)]
    [InlineData(0, 30, 90, null)]
    public void Best_FitsBothLevels(uint wanted, int fighter, int gatherer, uint? expected) =>
        Assert.Equal(expected, TreasureMaps.Best(Maps, wanted, fighter, gatherer)?.ItemId);
}
