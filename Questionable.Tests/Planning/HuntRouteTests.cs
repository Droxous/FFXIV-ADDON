// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class HuntRouteTests
{
    private static List<Vector3> Walk(HuntRoute route)
    {
        List<Vector3> spots = [];
        for (; route.Current is { } spot; route.Next++)
            spots.Add(spot);
        return spots;
    }

    [Fact]
    public void KnownSpots_ComeFirst()
    {
        Vector3 known = new(500, 0, 0);
        Vector3 near = new(10, 0, 0);
        Assert.Equal([known, near], Walk(HuntRoute.Create([known], Vector3.Zero, [near])));
    }

    [Fact]
    public void CloseSpots_AreMerged() =>
        Assert.Single(Walk(HuntRoute.Create([], Vector3.Zero, [new(10, 0, 0), new(20, 50, 0), new(80, 0, 0)])));

    [Fact]
    public void Route_GoesToTheNearest()
    {
        Vector3[] zone = [new(300, 0, 0), new(100, 0, 0), new(200, 0, 0)];
        Assert.Equal([100f, 200f, 300f], Walk(HuntRoute.Create([], Vector3.Zero, zone)).ConvertAll(x => x.X));
    }
}
