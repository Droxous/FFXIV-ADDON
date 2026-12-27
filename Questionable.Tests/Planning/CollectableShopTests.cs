// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Data;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class CollectableShopTests
{
    private static CollectableShop.Entry Entry(uint item, int level, int reward, int stars) => new(Job.CRP, item, "", level, 33913, reward, 100, stars);

    [Fact]
    public void Sort_PutsEasyHighLevelsFirst() =>
        Assert.Equal([3u, 2u, 1u, 4u], CollectableShop.Sort([Entry(4, 100, 200, 1), Entry(1, 90, 90, 0), Entry(2, 100, 80, 0), Entry(3, 100, 120, 0)])
            .Select(x => x.ItemId));

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, false)]
    [InlineData(2, true)]
    [InlineData(4, true)]
    [InlineData(0x104, true)]
    public void Headings_AreNoItems(uint kind, bool expected) => Assert.Equal(expected, CollectableTrade.Executor.IsHeading(kind));
}
