using System.Numerics;
using Questionable.Controller.Recovery;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class WayNotesTests
{
    private static Vector3 At(float x, float y = 0, float z = 0) => new(x, y, z);

    private static float[] Xs(WayNotes notes) => [.. notes.Copy().Select(x => x.X)];

    [Fact]
    public void Walk_KeepsPointsApart()
    {
        WayNotes notes = new();
        for (int i = 0; i <= 10; i++)
            notes.Add(1, At(i * 0.5f), afloat: false, jumping: false);
        Assert.Equal([0, 1.5f, 3, 4.5f, 5], Xs(notes));
    }

    [Fact]
    public void Loop_IsLeftOut()
    {
        WayNotes notes = new();
        foreach (float x in (float[])[0, 2, 4, 6, 4, 2])
            notes.Add(1, At(x), afloat: false, jumping: false);
        notes.Add(1, At(2, z: 3), afloat: false, jumping: false);
        Assert.Equal([(0, 0), (2, 0), (2, 3)], notes.Copy().Select(x => ((int)x.X, (int)x.Z)));
    }

    [Fact]
    public void Jump_IsMarkedWhereItStarts()
    {
        WayNotes notes = new();
        notes.Add(1, At(0), afloat: false, jumping: false);
        notes.Add(1, At(1), afloat: false, jumping: false);
        notes.Add(1, At(2, 1), afloat: false, jumping: true);
        notes.Add(1, At(3, 1), afloat: false, jumping: true);
        notes.Add(1, At(4, 0.5f), afloat: false, jumping: false);
        Assert.Equal([(0, false), (1, true), (4, false)], notes.Copy().Select(x => ((int)x.X, x.Jump)));
    }

    [Fact]
    public void Flight_OnlyKeepsTheLanding()
    {
        WayNotes notes = new();
        notes.Add(1, At(0), afloat: false, jumping: false);
        notes.Add(1, At(10, 10), afloat: true, jumping: false);
        notes.Add(1, At(20, 1), afloat: true, jumping: false);
        notes.Add(1, At(22), afloat: false, jumping: false);
        Assert.Equal([20, 22], Xs(notes));
    }

    [Theory]
    [InlineData(1, 100)]
    [InlineData(2, 3)]
    public void Teleport_StartsOver(uint zone, float x)
    {
        WayNotes notes = new();
        notes.Add(1, At(0), afloat: false, jumping: false);
        notes.Add(1, At(2), afloat: false, jumping: false);
        notes.Add(zone, At(x), afloat: false, jumping: false);
        Assert.Equal([x], Xs(notes));
    }
}
