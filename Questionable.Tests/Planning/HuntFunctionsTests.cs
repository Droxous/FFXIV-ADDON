// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Questionable.Functions;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class HuntFunctionsTests
{
    [Theory]
    [InlineData(1024, 1024, 100, 0, 0, 0, 0)]
    [InlineData(1224, 824, 100, 0, 0, 200, -200)]
    [InlineData(1224, 824, 200, 10, -20, 90, -80)]
    public void MapSpot_BecomesPosition(int x, int y, ushort size, short offsetX, short offsetY, float worldX, float worldY) =>
        Assert.Equal(new Vector2(worldX, worldY), HuntFunctions.ToWorld(x, y, size, offsetX, offsetY));
}
