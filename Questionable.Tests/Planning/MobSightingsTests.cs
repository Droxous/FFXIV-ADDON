// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.IO;
using System.Numerics;
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class MobSightingsTests
{
    private static MobSightings Create(string? file = null) => new(file, NullLogger<MobSightings>.Instance);

    [Fact]
    public void SameSpot_IsKeptOnce()
    {
        using MobSightings sightings = Create();
        sightings.Add(134, 5, new(0, 0, 0));
        sightings.Add(134, 5, new(20, 0, 0));
        sightings.Add(134, 5, new(100, 0, 0));
        Assert.Equal(2, sightings.Get(134, 5).Count);
        Assert.Empty(sightings.Get(135, 5));
    }

    [Fact]
    public void Spots_AreLimited()
    {
        using MobSightings sightings = Create();
        for (int i = 0; i < 20; i++)
            sightings.Add(134, 5, new(i * 100, 0, 0));
        Assert.Equal(MobSightings.MaxSpots, sightings.Get(134, 5).Count);
    }

    [Fact]
    public void Spots_SurviveARestart()
    {
        string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            using (MobSightings sightings = Create(file))
                sightings.Add(134, 5, new(1, 2, 3));
            using MobSightings again = Create(file);
            Assert.Equal([new Vector3(1, 2, 3)], again.Get(134, 5));
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void MissingMark_IsRemembered()
    {
        using MobSightings sightings = Create();
        sightings.NoteMissing(134, 5);
        Assert.True(sightings.IsMissing(134, 5));
        Assert.False(sightings.IsMissing(134, 6));
    }
}
