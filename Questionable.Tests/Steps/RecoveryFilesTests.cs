// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Recovery;
using Questionable.Controller.Steps.Movement;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class RecoveryFilesTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("recovery").FullName;

    private TravelMemory Memory() => new(Path.Combine(_folder, "memory.json"), NullLogger<TravelMemory>.Instance);
    private RunLog Log() => new(Path.Combine(_folder, "log.json"), NullLogger<RunLog>.Instance);

    [Fact]
    public void Memory_SurvivesRestart()
    {
        string key = TravelMemory.Key(153, new Vector3(1.4f, 2, 3), 77);
        Memory().Learn(key, ETravelTry.OnGround);
        Assert.Equal(ETravelTry.OnGround, Memory().Get(key));
        Memory().Forget(key);
        Assert.Null(Memory().Get(key));
    }

    [Fact]
    public void Memory_IgnoresPlainRetries()
    {
        TravelMemory memory = Memory();
        memory.Learn("1/2", ETravelTry.Again);
        memory.Learn("1/2", ETravelTry.FromAetheryte);
        Assert.Equal(0, memory.Count);
    }

    [Fact]
    public void Memory_StaysSmall()
    {
        TravelMemory memory = new((string?)null, NullLogger<TravelMemory>.Instance);
        for (int i = 0; i < TravelMemory.MaxSpots + 5; i++)
            memory.Learn(i.ToString(System.Globalization.CultureInfo.InvariantCulture), ETravelTry.Nearby);
        Assert.Equal(TravelMemory.MaxSpots, memory.Count);
    }

    [Fact]
    public void BrokenFiles_StartOver()
    {
        File.WriteAllText(Path.Combine(_folder, "memory.json"), "{ nope");
        File.WriteAllText(Path.Combine(_folder, "log.json"), "{ nope");
        Assert.Equal(0, Memory().Count);
        Assert.Empty(Log().Entries);
    }

    [Fact]
    public void Log_SurvivesRestartAndIsCapped()
    {
        RunLog log = Log();
        for (int i = 0; i < RunLog.MaxEntries + 3; i++)
            log.Add(ERunEvent.Problem, i.ToString(System.Globalization.CultureInfo.InvariantCulture));
        IReadOnlyList<RunLog.Entry> saved = Log().Entries;
        Assert.Equal(RunLog.MaxEntries, saved.Count);
        Assert.Equal((ERunEvent.Problem, "3"), (saved[0].Event, saved[0].Text));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
