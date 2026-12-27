// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Data;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class ItemOffersTests
{
    private static readonly Dictionary<uint, uint> Tomestones = new() { [2] = 49 };

    [Theory]
    [InlineData(2, 2, 49u)]
    [InlineData(2, 9, null)]
    [InlineData(3, 6, 41784u)]
    [InlineData(3, 1, null)]
    [InlineData(0, 26807, 26807u)]
    [InlineData(0, 5, null)]
    public void CurrencyOf_KnowsEachKind(byte costType, uint costId, uint? expected) =>
        Assert.Equal(expected, ItemOffers.CurrencyOf(costType, costId, Tomestones));

    [Fact]
    public void Affordable_CountsTheYield()
    {
        ItemOffers.Offer offer = new(1, ItemOffers.Seals, 1, Price: 200, Yield: 3);
        Assert.Equal(6, offer.Affordable(599));
        Assert.Equal(0, offer.Affordable(199));
        Assert.Equal(9999, offer.Affordable(long.MaxValue / 4));
    }
}
