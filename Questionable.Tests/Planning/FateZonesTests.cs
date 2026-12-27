// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Linq;
using Questionable.Data;
using Questionable.Model.Common.Converter;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class FateZonesTests
{
    [Fact]
    public void EveryLevel_HasAZone()
    {
        for (int level = 1; level <= 100; level++)
        {
            uint first = FateZones.For(level)[0];
            FateZones.Zone zone = FateZones.All.First(x => x.TerritoryId == first);
            Assert.InRange(level, zone.From, zone.To);
        }
    }

    [Fact]
    public void Zones_AreListedOnce() => Assert.Equal(FateZones.All.Count, FateZones.All.DistinctBy(x => x.TerritoryId).Count());

    [Theory]
    [InlineData(1, 14)]
    [InlineData(55, 60)]
    [InlineData(100, 100)]
    public void Zones_AreNeverTooHigh(int level, int highest) =>
        Assert.All(FateZones.For(level), id => Assert.True(FateZones.All.First(x => x.TerritoryId == id).From <= Math.Min(level, highest)));
}
