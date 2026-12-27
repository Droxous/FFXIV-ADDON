// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Data;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class MobSpotsTests
{
    [Fact]
    public void Data_IsComplete()
    {
        var (spots, duties) = MobSpots.Read();
        Assert.True(spots.Count > 900);
        Assert.NotEmpty(duties);
        Assert.All(spots.SelectMany(x => x), x =>
        {
            Assert.NotEqual(0u, x.TerritoryId);
            // Zones are 2048 yalms wide at most.
            Assert.InRange(x.X, -1100, 1100);
            Assert.InRange(x.Z, -1100, 1100);
            Assert.InRange(x.Level, 0, 100);
        });
    }
}
