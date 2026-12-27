// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class TrailTests
{
    private const uint Zone = 145;

    private static Trail Walked(params Vector3[] points)
    {
        Trail trail = new(new TestClock());
        foreach (Vector3 point in points)
            trail.Add(Zone, point, afloat: false);
        return trail;
    }

    private static Vector3[] Line(int length) => [.. Enumerable.Range(0, length + 1).Select(x => new Vector3(x, 0, 0))];

    [Fact]
    public void Back_FollowsTheWayHere()
    {
        // Around a corner, not straight through it.
        Trail trail = Walked([.. Line(3), new(3, 0, 1), new(3, 0, 2)]);
        Assert.Equal([new(3, 0, 1), new(3, 0, 0), new(2, 0, 0), new(1, 0, 0), new(0, 0, 0)], trail.Back(Zone, new(3, 0, 2.1f), 3.5f));
    }

    [Fact]
    public void Back_StopsFarEnough() => Assert.Equal(16, Walked(Line(20)).Back(Zone, new(20, 0, 0), 4)[^1].X);

    [Fact]
    public void BackAndForth_IsLeftOut()
    {
        Trail trail = Walked([.. Line(5), new(4, 0, 0), new(5, 0, 0), new(4, 0, 0), new(5, 0, 0)]);
        Assert.Equal([4f, 3f, 2f, 1f], trail.Back(Zone, new(5, 0, 0), 4).Select(x => x.X));
    }

    [Fact]
    public void AfterSteppingBack_KeepsTheRest()
    {
        Trail trail = Walked([.. Line(20), new(12, 0, 0)]);
        Assert.Equal(4, trail.Back(Zone, new(12, 0, 0), 8)[^1].X);
    }

    [Theory]
    [InlineData(20, 0, 0)] // Teleport
    [InlineData(5.5f, -2, 0)] // Off a ledge
    public void LostTrail_GivesNoWayBack(float x, float y, float z)
    {
        Trail trail = Walked([.. Line(5), new(x, y, z)]);
        Assert.Empty(trail.Back(Zone, new(x, y, z), 4));
    }

    [Fact]
    public void OtherZone_GivesNoWayBack() => Assert.Empty(Walked(Line(5)).Back(Zone + 1, new(5, 0, 0), 4));

    [Fact]
    public void NoTrail_GoesBehind()
    {
        Vector3[] way = Trail.Behind(new(0, 5, 0), rotation: 0, spot => spot, (_, _) => true);
        Assert.Equal(-Trail.MaxGap, Assert.Single(way).Z, 3f);
    }

    [Fact]
    public void Behind_NeedsFreeGround()
    {
        // A ledge right behind, a wall diagonally: what's left is to the side.
        Vector3[] way = Trail.Behind(Vector3.Zero, rotation: 0, spot => spot.Z < -2.9f ? null : spot, (_, to) => to.Z > -1);
        Assert.Equal(Trail.MaxGap, MathF.Abs(Assert.Single(way).X), 3f);
        Assert.Empty(Trail.Behind(Vector3.Zero, rotation: 0, spot => spot with { Y = -10 }, (_, _) => true));
    }

    [Fact]
    public void SameCorner_CountsUp()
    {
        TestClock clock = new();
        Trail trail = new(clock);
        Assert.Equal(0, trail.Caught(Zone, new(0, 0, 0)));
        Assert.Equal(1, trail.Caught(Zone, new(2, 0, 1)));
        Assert.Equal(0, trail.Caught(Zone, new(50, 0, 0)));
        clock.Advance(Trail.CaughtMemory + TimeSpan.FromSeconds(1));
        Assert.Equal(0, trail.Caught(Zone, new(0, 0, 0)));
    }
}
