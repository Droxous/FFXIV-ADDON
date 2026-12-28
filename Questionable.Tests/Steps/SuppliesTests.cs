// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Shared;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class SuppliesTests
{
    private static readonly Supplies.Sold[] Shop =
    [
        new(new(4551, 0.32f, 160), 28), new(new(4552, 0.32f, 340), 146),
        new(new(4553, 0.28f, 660), 528), new(new(4554, 0.24f, 1040), 887),
    ];

    [Theory]
    [InlineData(400u, 1_000_000, 4551u)]
    [InlineData(1000u, 1_000_000, 4552u)]
    [InlineData(3500u, 1_000_000, 4554u)]
    [InlineData(3500u, 100_000, 4553u)]
    [InlineData(1000u, 5_000, 4551u)]
    [InlineData(1000u, 1_000, null)]
    [InlineData(60_000u, 1_000_000, null)]
    public void Potion_FitsHealthAndGil(uint maxHealth, long gil, uint? expected) =>
        Assert.Equal(expected, Supplies.Choose(Shop, maxHealth, gil)?.Item);

    [Fact]
    public void WeakPotions_DontCount()
    {
        Assert.True(Supplies.IsLow([], 340));
        Assert.True(Supplies.IsLow([(160, 50), (340, 2)], 340));
        Assert.False(Supplies.IsLow([(320, 2), (340, 1)], 340));
    }
}
