// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Planning;
using Xunit;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Tests.Planning;

public sealed class PlanSaveTests : IDisposable
{
    private static readonly DateTime Now = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);
    private readonly string _folder = Directory.CreateTempSubdirectory("plan").FullName;

    private string SaveFile => Path.Combine(_folder, "plan.json");
    private PlanSave Create() => new(SaveFile, NullLogger<PlanSave>.Instance);
    private static PlanSave.State State(PlanProgress progress) => new(7, Now, TimeSpan.FromHours(2), 19, 50, Interrupted: true, PlanSave.Read(progress));

    [Fact]
    public void Progress_SurvivesRestart()
    {
        PlanGoal hunts = new() { Kind = EGoal.Hunts };
        PlanGoal dungeon = new() { Kind = EGoal.Dungeon, DutyId = 4, Count = 10 };
        PlanProgress before = new([hunts, dungeon]);
        PlanProgress.Finish(before.Entries[0], "Done");
        before.Entries[1].Count = 6;
        before.Entries[1].Worked = TimeSpan.FromMinutes(90);
        before.Entries[1].NotBefore = Now.AddMinutes(5);
        Create().Write(State(before));

        PlanSave.State save = Create().For(7, Now.AddHours(1))!;
        PlanProgress after = new([hunts, dungeon]);
        PlanSave.Restore(after, save.Items);

        Assert.True(save.Interrupted);
        Assert.Equal(TimeSpan.FromHours(2), save.Ran);
        Assert.True(after.Entries[0].Finished);
        Assert.Equal(6, after.Entries[1].Count);
        Assert.Equal(TimeSpan.FromMinutes(90), after.Entries[1].Worked);
        Assert.Equal(Now.AddMinutes(5), after.Entries[1].NotBefore);
    }

    [Fact]
    public void ChangedGoal_StartsOver()
    {
        PlanProgress before = new([new() { Kind = EGoal.Fates, Count = 5 }]);
        before.Entries[0].Count = 4;
        PlanProgress after = new([new() { Kind = EGoal.Fates, Count = 9 }]);
        PlanSave.Restore(after, PlanSave.Read(before));
        Assert.Equal(0, after.Entries[0].Count);
    }

    [Fact]
    public void Save_FitsCharacterAndDay()
    {
        PlanSave save = Create();
        PlanProgress progress = new([new() { Kind = EGoal.Hunts }]);
        save.Write(State(progress));
        Assert.NotNull(save.For(7, Now));
        Assert.Null(save.For(8, Now));
        Assert.Null(save.For(null, Now));
        Assert.Null(save.For(7, Now + PlanSave.KeptFor));

        PlanProgress.Finish(progress.Entries[0], null);
        save.Write(State(progress));
        Assert.Null(save.For(7, Now));
        save.Clear();
        Assert.False(File.Exists(SaveFile));
    }

    [Fact]
    public void BrokenFile_IsIgnored()
    {
        File.WriteAllText(SaveFile, "{ nope");
        Assert.Null(Create().For(7, Now));
        File.WriteAllText(SaveFile, "{}");
        Assert.Null(Create().For(7, Now));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
