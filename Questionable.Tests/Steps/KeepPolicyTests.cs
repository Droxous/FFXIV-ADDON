using System.Numerics;
using Questionable.Controller;
using Questionable.Controller.Recovery;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class KeepPolicyTests
{
    private static readonly QuestId Quest = new(1234);
    private readonly TestClock _clock = new();
    private readonly KeepPolicy _policy;

    public KeepPolicyTests()
    {
        _policy = new(_clock);
        _policy.Begin();
    }

    private EKeep Decide(EStopCause cause, QuestId? quest = null, bool skipped = false, bool maySkip = true, byte sequence = 1) =>
        Decide(out _, cause, quest, skipped, maySkip, sequence);

    private EKeep Decide(out TimeSpan wait, EStopCause cause, QuestId? quest = null, bool skipped = false, bool maySkip = true,
        byte sequence = 1) =>
        _policy.Decide(new(cause, quest, sequence), skipped, maySkip, TimeSpan.FromHours(6), out wait);

    [Theory]
    [InlineData(nameof(EStopCause.Player))]
    [InlineData(nameof(EStopCause.Finished))]
    [InlineData(nameof(EStopCause.NothingLeft))]
    public void WantedStop_StaysStopped(string cause) =>
        Assert.Equal(EKeep.LeaveStopped, Decide(Enum.Parse<EStopCause>(cause), Quest));

    [Fact]
    public void SecondFailure_SkipsQuest()
    {
        Assert.Equal(EKeep.Restart, Decide(EStopCause.Problem, Quest));
        Assert.Equal(EKeep.SetAside, Decide(EStopCause.Problem, Quest));
    }

    [Fact]
    public void OtherSequence_CountsAnew()
    {
        Decide(EStopCause.Problem, Quest);
        Assert.Equal(EKeep.Restart, Decide(EStopCause.Problem, Quest, sequence: 2));
    }

    [Fact]
    public void Hopeless_SkipsAtOnce() => Assert.Equal(EKeep.SetAside, Decide(EStopCause.Hopeless, Quest));

    [Fact]
    public void SkippingOff_KeepsRestarting()
    {
        for (int i = 0; i < 5; i++)
            Assert.Equal(EKeep.Restart, Decide(EStopCause.Hopeless, Quest, maySkip: false));
    }

    [Fact]
    public void UnknownQuest_WaitsLongerEachTime()
    {
        Decide(out TimeSpan first, EStopCause.Problem);
        Decide(out TimeSpan second, EStopCause.Problem);
        Assert.True(second > first);
        _policy.Observe(Quest, 3);
        Decide(out TimeSpan afterProgress, EStopCause.Problem);
        Assert.Equal(first, afterProgress);
    }

    [Fact]
    public void OnlySkippedLeft_WaitsThenTriesAgain()
    {
        Decide(EStopCause.Problem, Quest);
        Decide(EStopCause.Problem, Quest);
        Assert.Equal(EKeep.WaitRound, Decide(out TimeSpan wait, EStopCause.NothingLeft, skipped: true));
        Assert.True(wait >= TimeSpan.FromMinutes(2));
        Assert.Equal(EKeep.Restart, Decide(EStopCause.Problem, Quest));
    }

    [Fact]
    public void NoProgressForHours_GivesUp()
    {
        _policy.Observe(Quest, 1);
        _clock.Advance(TimeSpan.FromHours(5));
        _policy.Observe(Quest, 1);
        Assert.Equal(EKeep.Restart, Decide(EStopCause.Problem));
        _clock.Advance(TimeSpan.FromHours(1));
        Assert.Equal(EKeep.LeaveStopped, Decide(EStopCause.Problem));
    }

    [Theory]
    [InlineData("Task failed to update", false, false, false, nameof(EStopCause.Problem))]
    [InlineData("Task failed to update", false, true, true, nameof(EStopCause.Player))]
    [InlineData("Task failed to update", false, false, true, nameof(EStopCause.Hopeless))]
    [InlineData("Logged out", false, false, false, nameof(EStopCause.Player))]
    [InlineData("Unknown step", false, false, false, nameof(EStopCause.Hopeless))]
    [InlineData("Task end", false, false, false, nameof(EStopCause.Hopeless))]
    [InlineData("Battle lost", false, false, false, nameof(EStopCause.Problem))]
    [InlineData(QuestController.NoQuestReason, true, false, false, nameof(EStopCause.NothingLeft))]
    [InlineData("Level stop condition reached [50]", true, false, false, nameof(EStopCause.Finished))]
    public void CauseOf_ReadsStop(string reason, bool finished, bool byPlayer, bool needsPlayer, string expected) =>
        Assert.Equal(Enum.Parse<EStopCause>(expected), RunKeeper.CauseOf(reason, finished, byPlayer, needsPlayer));

    [Fact]
    public void StepRetries_StopAfterMax()
    {
        StepRetries retries = new();
        for (int i = 0; i < StepRetries.Max; i++)
            Assert.NotNull(retries.Next((Quest, 1, 2)));
        Assert.Null(retries.Next((Quest, 1, 2)));
        Assert.NotNull(retries.Next((Quest, 1, 3)));
    }

    [Fact]
    public void IdleWatch_FiresOnlyWhenStill()
    {
        IdleWatch watch = new(_clock);
        object task = new();
        TimeSpan limit = TimeSpan.FromMinutes(4);
        Assert.False(watch.Update(task, Vector3.Zero, busy: false, limit));
        _clock.Advance(TimeSpan.FromMinutes(3));
        Assert.False(watch.Update(task, new(5, 0, 0), busy: false, limit));
        _clock.Advance(TimeSpan.FromMinutes(3));
        Assert.False(watch.Update(task, new(5, 0, 0), busy: true, limit));
        _clock.Advance(TimeSpan.FromMinutes(4));
        Assert.True(watch.Update(task, new(5, 0, 0), busy: false, limit));
    }

    [Fact]
    public void SingleQuest_TriesThreeTimes()
    {
        Assert.NotNull(RunKeeper.SingleWait(EStopCause.Problem, 0));
        Assert.True(RunKeeper.SingleWait(EStopCause.Problem, 2) > RunKeeper.SingleWait(EStopCause.Problem, 0));
        Assert.Null(RunKeeper.SingleWait(EStopCause.Problem, 3));
        Assert.Null(RunKeeper.SingleWait(EStopCause.Hopeless, 0));
        Assert.Null(RunKeeper.SingleWait(EStopCause.Player, 0));
        Assert.Null(RunKeeper.SingleWait(EStopCause.Finished, 0));
    }

    [Theory]
    [InlineData("Problem", 0, true)]
    [InlineData("Hopeless", 4, true)]
    [InlineData("Problem", 5, false)]
    [InlineData("Player", 0, false)]
    [InlineData("Finished", 0, false)]
    public void QuestBattle_GoesOnAfterProblems(string cause, int tries, bool expected) =>
        Assert.Equal(expected, RunKeeper.KeepsBattle(Enum.Parse<EStopCause>(cause), tries));
}
