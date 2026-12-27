// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Recovery;
using Xunit;
using Wall = Questionable.Controller.Recovery.WallMemory.Wall;

namespace Questionable.Tests.Steps;

public sealed class WallMemoryTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("walls").FullName;

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    private WallMemory Memory() => new(Path.Combine(_folder, "walls.json"), mappingTheRealm: null, NullLogger<WallMemory>.Instance);

    [Theory]
    [InlineData(0f, 0, 1)]
    [InlineData(MathF.PI / 2, 1, 0)]
    [InlineData(MathF.PI, 0, -1)]
    public void Ahead_IsWhereThePlayerLooks(float rotation, float x, float z)
    {
        for (int hits = 0; hits < WallWatch.MaxHits; hits++)
        {
            Vector3 player = new(100, 5, -50);
            Wall wall = WallMemory.Ahead(153, player, rotation, inFlight: false, hits);
            Vector2 way = new(wall.X - player.X, wall.Z - player.Z);
            Assert.Equal(WallMemory.FirstRadius * MathF.Pow(2, hits), wall.Radius);
            // The player has to be outside of it, or no route starts there.
            Assert.True(way.Length() > wall.Radius + 0.9f);
            Assert.True(Vector2.Distance(Vector2.Normalize(way), new(x, z)) < 0.05f);
        }
    }

    [Fact]
    public void Walls_SurviveARestart()
    {
        Wall wall = new(153, 1.5f, -2, 3, InFlight: true);
        Memory().Keep([wall, wall]);
        Assert.Equal(1, Memory().Count);
        Memory().Clear();
        Assert.Equal(0, Memory().Count);
    }

    [Fact]
    public void Walls_StayFew()
    {
        WallMemory memory = Memory();
        memory.Keep(Enumerable.Range(0, WallMemory.MaxWalls + 5).Select(x => new Wall(153, x, 0, 3, InFlight: false)));
        Assert.Equal(WallMemory.MaxWalls, memory.Count);
    }

    [Fact]
    public void BrokenFile_StartsOver()
    {
        File.WriteAllText(Path.Combine(_folder, "walls.json"), "[null, {");
        Assert.Equal(0, Memory().Count);
    }

    [Fact]
    public void SlidingAlongAWall_IsNoticed()
    {
        TestClock clock = new();
        IdleWatch watch = new(clock, WallWatch.PinnedRadius);
        bool pinned = false;
        for (int i = 0; i < 10 && !pinned; i++)
        {
            pinned = watch.Update(this, new Vector3(i % 3, 0, 0), busy: false, WallWatch.PinnedLimit);
            clock.Advance(TimeSpan.FromSeconds(1));
        }

        Assert.True(pinned);
    }

    // Tireless Navigation needs up to 21 seconds, and leaves the spot for a moment at least every 16.
    [Theory]
    [InlineData(true, 16, false)]
    [InlineData(true, 21, true)]
    [InlineData(false, 8, true)]
    public void WalkingBackItself_GetsMoreTime(bool walksBack, int seconds, bool expected)
    {
        TestClock clock = new();
        IdleWatch watch = new(clock, WallWatch.PinnedRadius);
        watch.Update(this, Vector3.Zero, busy: false, WallWatch.Limit(walksBack));
        clock.Advance(TimeSpan.FromSeconds(seconds));
        Assert.Equal(expected, watch.Update(this, Vector3.Zero, busy: false, WallWatch.Limit(walksBack)));
    }

    [Theory]
    [InlineData(2, true, true)]
    [InlineData(1, true, false)]
    [InlineData(2, false, false)]
    [InlineData(3, false, true)]
    public void GivingUp_CountsAsStuck(int seconds, bool walksBack, bool expected) =>
        Assert.Equal(expected, WallWatch.StoodStill(TimeSpan.FromSeconds(seconds), walksBack));

    [Theory]
    [InlineData(null, false)]
    [InlineData(2, true)]
    [InlineData(6, false)]
    public void PlanningAgain_KeepsCounting(int? secondsAgo, bool expected)
    {
        DateTime now = new(2026, 1, 1);
        Assert.Equal(expected, WallWatch.IsUnderway(secondsAgo is { } s ? now.AddSeconds(-s) : null, now));
    }

    [Fact]
    public void WalkingSlowly_IsNotStuck()
    {
        TestClock clock = new();
        IdleWatch watch = new(clock, WallWatch.PinnedRadius);
        for (int i = 0; i < 60; i++)
        {
            Assert.False(watch.Update(this, new Vector3(i * 2, 0, 0), busy: false, WallWatch.PinnedLimit));
            clock.Advance(TimeSpan.FromSeconds(1));
        }
    }
}
