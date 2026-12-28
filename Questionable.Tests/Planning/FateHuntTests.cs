// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Questionable.Data;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class FateHuntTests
{
    [Fact]
    public void ClosedZones_AreLeftOut()
    {
        List<uint> all = FateZones.For(35);
        Assert.Equal(all.Where(x => x != all[0]), FateHunt.ZonesFor(35, 0, x => x != all[0]));
        Assert.Empty(FateHunt.ZonesFor(35, 137, _ => false));
        Assert.Equal([137u], FateHunt.ZonesFor(35, 137, _ => true));
    }

    [Theory]
    [InlineData(130u, 1u)]
    [InlineData(1u, 2u)]
    [InlineData(3u, 1u)]
    public void Zones_TakeTurns(uint here, uint expected) => Assert.Equal(expected, FateHunt.After([1, 2, 3], here));
}
