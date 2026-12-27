// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Functions;
using Questionable.Model.Common;
using Xunit;
using CfcData = Questionable.Data.TerritoryData.CfcData;
using Order = Questionable.Functions.BingoBook.Order;

namespace Questionable.Tests.Planning;

public sealed class BingoBookTests
{
    private static CfcData Dungeon(byte level) => new(1, "", 1, 0, level, EContentType.Dungeons, level);

    [Theory]
    [InlineData(1, 60, 0, 60, true)]
    [InlineData(1, 60, 0, 61, false)]
    [InlineData(2, 49, 1, 35, true)]
    [InlineData(2, 49, 1, 50, false)]
    [InlineData(5, 59, 51, 55, true)]
    [InlineData(5, 79, 51, 60, false)]
    [InlineData(5, 49, 1, 20, true)]
    [InlineData(6, 60, 50, 50, true)]
    [InlineData(6, 60, 50, 60, true)]
    [InlineData(6, 60, 50, 55, false)]
    [InlineData(7, 60, 50, 55, false)]
    [InlineData(3, 60, 1, 55, false)]
    public void Dungeon_CountsByLevel(uint kind, uint data, uint other, byte level, bool expected) =>
        Assert.Equal(expected, BingoBook.Counts(new Order(kind, data, other), Dungeon(level), 7));

    [Fact]
    public void OneDuty_IsNamedByItsContent()
    {
        Assert.True(BingoBook.Counts(new Order(0, 7, 0), Dungeon(60), 7));
        Assert.False(BingoBook.Counts(new Order(0, 7, 0), Dungeon(60), 8));
        Assert.False(BingoBook.Counts(new Order(0, 0, 0), Dungeon(60), 0));
    }

    [Fact]
    public void Trials_CountOnlyForTrials() =>
        Assert.True(BingoBook.Counts(new Order(7, 60, 50), Dungeon(55) with { ContentType = EContentType.Trials }, 7));
}
