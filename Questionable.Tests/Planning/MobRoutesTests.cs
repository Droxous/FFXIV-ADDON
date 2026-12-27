// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class MobRoutesTests
{
    [Fact]
    public void SamePlace_IsKeptOnce()
    {
        Vector3 seen = new(10, 5, 10);
        Vector3 far = new(500, 0, 500);
        Assert.Equal([seen, far], MobRoutes.Merge([seen], [new(11, 80, 10), far]));
    }

    [Fact]
    public void Height_IsFromNearestPlace()
    {
        Assert.Equal(new Vector3(10, 42, 10), MobRoutes.OnGround(10, 10, [new(0, 42, 0), new(300, 7, 300)]));
        Assert.Equal(new Vector3(10, 0, 10), MobRoutes.OnGround(10, 10, []));
    }
}
