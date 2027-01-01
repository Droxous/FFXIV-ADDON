using Questionable.Controller.Planning;
using Xunit;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Tests.Planning;

public sealed class PlanProgressTests
{
    private static readonly DateTime Now = new(2026, 12, 27, 22, 0, 0, DateTimeKind.Local);

    private static PlanProgress Create(params PlanGoal[] goals) => new(goals);

    [Fact]
    public void DisabledGoal_IsLeftOut()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Story, Enabled = false }, new() { Kind = EGoal.Fates });
        Assert.Equal(EGoal.Fates, plan.Next(Now)!.Goal.Kind);
        Assert.Single(plan.Entries);
    }

    [Fact]
    public void Other_HasToBeReady()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Story }, new() { Kind = EGoal.Fates });
        PlanProgress.Entry story = plan.Next(Now)!;
        Assert.True(plan.HasOther(story, Now, _ => true));
        Assert.False(plan.HasOther(story, Now, _ => false));
        PlanProgress.Block(plan.Entries[1], Now.AddMinutes(5), "later");
        Assert.False(plan.HasOther(story, Now, _ => true));
    }

    [Fact]
    public void Failures_LetTheNextGoalRun()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Story }, new() { Kind = EGoal.Fates });
        PlanProgress.Entry story = plan.Next(Now)!;
        Assert.False(plan.Failed(story, Now, "a"));
        Assert.Same(story, plan.Next(Now));
        Assert.False(plan.Failed(story, Now, "b"));
        Assert.True(plan.Failed(story, Now, "c"));

        Assert.Equal(EGoal.Fates, plan.Next(Now)!.Goal.Kind);
        // It's the more important one, so it goes first again.
        Assert.Same(story, plan.Next(Now.AddMinutes(16)));
    }

    [Fact]
    public void FailedQuests_LetOthersRun()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.SideQuests }, new() { Kind = EGoal.Fates });
        PlanProgress.Entry quests = plan.Next(Now)!;
        for (int i = 1; i < PlanProgress.MaxListFailures; i++)
            Assert.False(plan.Failed(quests, Now, "x"));
        Assert.Same(quests, plan.Next(Now));
        Assert.True(plan.Failed(quests, Now, "x"));
        Assert.Equal(EGoal.Fates, plan.Next(Now)!.Goal.Kind);
    }

    [Fact]
    public void Unblock_ChecksBlockedGoalsAgain()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.SideQuests }, new() { Kind = EGoal.LevelJob }, new() { Kind = EGoal.Hunts });
        PlanProgress.Block(plan.Entries[0], Now.AddMinutes(20), "needs a level");
        PlanProgress.FinishUntil(plan.Entries[2], Now.AddDays(1), "done for today");
        PlanProgress.Finish(plan.Entries[1], "level 100");
        Assert.Null(plan.Next(Now));
        plan.Unblock();
        Assert.Same(plan.Entries[0], plan.Next(Now));
        Assert.Equal(Now.AddDays(1), plan.Entries[2].NotBefore);
    }

    [Fact]
    public void RunningGoal_NamesItsZonesFirst()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Aetherytes }, new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Leves });
        Assert.Equal([2u, 12u, 1u, 11u, 3u, 13u], ZonesOf(plan, plan.Entries[1]));
        Assert.Equal([1u, 11u, 2u, 12u, 3u, 13u], ZonesOf(plan, running: null));
    }

    [Fact]
    public void GoalsNotDue_NameNoZones()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Aetherytes }, new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Leves },
            new() { Kind = EGoal.Dungeon, Count = 1 }, new() { Kind = EGoal.Fates, Enabled = false }, new() { Kind = EGoal.Treasure });
        PlanProgress.Finish(plan.Entries[0], null);
        PlanProgress.FinishUntil(plan.Entries[1], Now.AddHours(5), "tomorrow");
        PlanProgress.Block(plan.Entries[2], Now.AddMinutes(20), "blocked");
        plan.Succeeded(plan.Entries[3], 1);
        Assert.Equal([EGoal.Treasure], plan.ComingUp(running: null, Now).Select(x => x.Goal.Kind));
        // The running one was due when it began.
        Assert.Equal([EGoal.Leves, EGoal.Treasure], plan.ComingUp(plan.Entries[2], Now).Select(x => x.Goal.Kind));
        Assert.Equal([EGoal.Treasure], plan.ComingUp(plan.Entries[0], Now).Select(x => x.Goal.Kind));
    }

    [Fact]
    public void UnreadyGoal_NamesNoZones()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Aetherytes }, new() { Kind = EGoal.Hunts });
        Assert.Equal([2u], PlanProgress.Zones(plan.Entries, x => x.Kind == EGoal.Hunts ? [2] : [1], x => x.Kind == EGoal.Hunts));
    }

    [Fact]
    public void EnoughZones_AskNoMoreGoals()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Aetherytes }, new() { Kind = EGoal.Hunts });
        List<EGoal> asked = [];
        Assert.Equal([1u, 2u, 3u], PlanProgress.Zones(plan.Entries, x =>
        {
            asked.Add(x.Kind);
            return [1, 2, 3, 4];
        }, _ => true).Take(3));
        Assert.Equal([EGoal.Aetherytes], asked);
    }

    // Two for each goal: 1 and 11 for the first, 2 and 12 for the second.
    private static IEnumerable<uint> ZonesOf(PlanProgress plan, PlanProgress.Entry? running)
    {
        List<PlanGoal> goals = [.. plan.Entries.Select(x => x.Goal)];
        return PlanProgress.Zones(plan.ComingUp(running, Now), x => [(uint)goals.IndexOf(x) + 1, (uint)goals.IndexOf(x) + 11], _ => true);
    }

    [Fact]
    public void RepeatedHolds_GetLonger()
    {
        PlanProgress plan = Create(new PlanGoal());
        PlanProgress.Entry entry = plan.Entries[0];
        List<double> waits = [];
        for (int i = 0; i < 4 * PlanProgress.MaxFailures; i++)
            if (plan.Failed(entry, Now, "x"))
                waits.Add((entry.NotBefore!.Value - Now).TotalMinutes);
        Assert.Equal([15, 45, 120, 120], waits);
    }

    [Fact]
    public void TimeUp_HoldsAtOnce()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Fish }, new() { Kind = EGoal.Fates });
        Assert.True(plan.Failed(plan.Next(Now)!, Now, "x", holdNow: true));
        Assert.Equal(EGoal.Fates, plan.Next(Now)!.Goal.Kind);
    }

    [Fact]
    public void WayToTheGoal_KeepsFailures()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Fates });
        PlanProgress.Entry entry = plan.Entries[0];
        for (int i = 1; i < PlanProgress.MaxFailures; i++)
        {
            Assert.False(plan.Failed(entry, Now, "x"));
            // Going to another zone works every time.
            plan.Succeeded(entry, 0, proven: false);
        }

        Assert.Equal(Now, plan.FailingSince);
        Assert.True(plan.Failed(entry, Now, "x"));
        Assert.Equal(EGoal.Fates, plan.Next(Now)!.Goal.Kind);
    }

    [Fact]
    public void DoneForToday_ComesBack()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Fates });
        plan.Failed(plan.Entries[0], Now, "x", holdNow: true);
        Assert.False(plan.ComesBack);
        PlanProgress.FinishUntil(plan.Entries[1], Now.AddHours(20), "x");
        Assert.True(plan.ComesBack);
    }

    [Fact]
    public void Success_ClearsFailures()
    {
        PlanProgress plan = Create(new PlanGoal());
        PlanProgress.Entry entry = plan.Entries[0];
        plan.Failed(entry, Now, "x");
        Assert.Equal(Now, plan.FailingSince);
        plan.Succeeded(entry, 1);
        Assert.Null(plan.FailingSince);
        Assert.Equal((0, 1), (entry.Failures, entry.Count));
    }

    [Theory]
    [InlineData(0, 0, 50, 500, false)]
    [InlineData(3, 0, 2, 500, false)]
    [InlineData(3, 0, 3, 0, true)]
    [InlineData(0, 60, 0, 59, false)]
    [InlineData(0, 60, 0, 60, true)]
    public void Limits_EndAGoal(int count, int minutes, int done, int worked, bool reached)
    {
        PlanProgress.Entry entry = Create(new PlanGoal { Count = count, Minutes = minutes }).Entries[0];
        entry.Count = done;
        entry.Worked = TimeSpan.FromMinutes(worked);
        Assert.Equal(reached, entry.IsLimitReached);
    }

    [Fact]
    public void CommandWait_IsNoLimit()
    {
        PlanProgress.Entry entry = Create(new PlanGoal { Kind = EGoal.Command, Minutes = 5 }).Entries[0];
        entry.Worked = TimeSpan.FromMinutes(10);
        Assert.False(entry.IsLimitReached);
    }

    [Fact]
    public void BlockedGoal_DoesNotStopTheRepeat()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Cactpot }, new() { Kind = EGoal.Dungeon, Count = 1 });
        PlanProgress.Finish(plan.Entries[1], "Done");
        for (int i = 0; i < PlanProgress.MaxBlocks; i++)
        {
            Assert.False(plan.CanRestart);
            PlanProgress.Block(plan.Entries[0], Now.AddMinutes(20), "x");
        }

        Assert.True(plan.CanRestart);
    }

    [Fact]
    public void FinishedGoal_RepeatsOnlyInALoop()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Cactpot }, new() { Kind = EGoal.Dungeon, Count = 1 });
        PlanProgress.Finish(plan.Entries[1], "Done");
        for (int i = 0; i < PlanProgress.MaxBlocks; i++)
            PlanProgress.Block(plan.Entries[0], Now.AddMinutes(20), "x");

        Assert.True(plan.StartsOver(loops: true));
        Assert.False(plan.StartsOver(loops: false));
    }

    [Fact]
    public void DoneToday_DoesNotStopTheRepeat()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Dailies }, new() { Kind = EGoal.Dungeon, Count = 1 });
        PlanProgress.FinishUntil(plan.Entries[0], Now.AddHours(5), "Done for today");
        Assert.False(plan.CanRestart);

        PlanProgress.Finish(plan.Entries[1], "Done");
        Assert.True(plan.CanRestart);

        plan.Restart();
        Assert.Equal(EGoal.Dungeon, plan.Next(Now)!.Goal.Kind);
        Assert.Equal(EGoal.Dailies, plan.Next(Now.AddHours(6))!.Goal.Kind);
    }

    [Fact]
    public void OnlyBlockedGoals_StartTheClock()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.OceanFishing });
        PlanProgress.Block(plan.Entries[0], Now.AddMinutes(20), "No plugin");
        PlanProgress.Wait(plan.Entries[1], Now.AddHours(1), "later");
        // The boat is sure to come.
        plan.NoteIdle(Now);
        Assert.Null(plan.FailingSince);
        Assert.Same(plan.Entries[0], plan.FirstBack);

        PlanProgress.Finish(plan.Entries[1], null);
        plan.NoteIdle(Now);
        plan.NoteIdle(Now.AddHours(1));
        Assert.Equal(Now, plan.FailingSince);
        plan.NoteWork();
        Assert.Null(plan.FailingSince);
    }

    [Fact]
    public void GoalsInTurn_AreAllDue()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Story }, new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Fates });
        PlanProgress.Hold(plan.Entries[1], Now.AddMinutes(5), "x");
        Assert.Equal([plan.Entries[0], plan.Entries[2]], plan.Due(Now));
    }

    [Fact]
    public void BlockedGoals_AreStuck()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Dungeon });
        PlanProgress.Finish(plan.Entries[1], "Done");
        for (int i = 0; i < PlanProgress.MaxBlocks; i++)
        {
            Assert.False(plan.IsStuck);
            PlanProgress.Block(plan.Entries[0], Now, "No plugin");
        }

        Assert.True(plan.IsStuck);
        plan.Succeeded(plan.Entries[0], 1);
        Assert.False(plan.IsStuck);
    }

    [Theory]
    [InlineData(1000, 0, 100)]
    [InlineData(960, 40, 60)]
    [InlineData(900, 100, 0)]
    [InlineData(500, 0, 50)]
    [InlineData(5000, 0, 500)]
    [InlineData(0, 500, 0)]
    public void CraftBudget_CountsOnlyCrafts(long now, long spent, long left) => Assert.Equal(left, CraftPick.Budget(now, spent));

    [Fact]
    public void Restart_KeepsHolds()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.Dailies }, new() { Kind = EGoal.Dungeon, Count = 1 });
        PlanProgress.Hold(plan.Entries[0], Now.AddHours(5), "Done for today");
        plan.Succeeded(plan.Entries[1], 1);
        PlanProgress.Finish(plan.Entries[1], "Done");
        Assert.Null(plan.Next(Now));
        Assert.False(plan.AllFinished);

        plan.Restart();
        Assert.Equal(EGoal.Dungeon, plan.Next(Now)!.Goal.Kind);
        Assert.Equal(0, plan.Entries[1].Count);
    }

    [Fact]
    public void WaitingGoal_LetsOthersStartOver()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.OceanFishing }, new() { Kind = EGoal.Dungeon, Count = 1 });
        PlanProgress.Wait(plan.Entries[0], Now.AddHours(1), "later");
        Assert.Equal(EGoal.Dungeon, plan.Next(Now)!.Goal.Kind);

        PlanProgress.Finish(plan.Entries[1], null);
        Assert.False(plan.IsStuck);
        Assert.True(plan.CanRestart);
        Assert.Equal(EGoal.OceanFishing, plan.Next(Now.AddHours(1))!.Goal.Kind);
    }

    [Fact]
    public void EarlierGoal_IsDueBefore()
    {
        PlanProgress plan = Create(new() { Kind = EGoal.OceanFishing }, new() { Kind = EGoal.Story }, new() { Kind = EGoal.Fates });
        PlanProgress.Wait(plan.Entries[0], Now.AddHours(1), "later");

        Assert.Empty(plan.DueBefore(plan.Entries[1], Now));
        Assert.Equal([plan.Entries[0]], plan.DueBefore(plan.Entries[1], Now.AddHours(1)));
        Assert.Empty(plan.DueBefore(plan.Entries[0], Now.AddHours(1)));
    }
}
