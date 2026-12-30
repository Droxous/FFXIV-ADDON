using Questionable.Controller.Steps.Interactions;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class InteractTests
{
    [Fact]
    public void Retry_WaitsWhileBusyThenGivesUp()
    {
        DateTime start = new(2026, 1, 1);
        InteractRetry retry = new(start);

        Assert.False(retry.Due(start.AddSeconds(1), occupied: false));
        Assert.False(retry.Due(start.AddSeconds(10), occupied: true));
        Assert.False(retry.Due(start.AddSeconds(11), occupied: false));
        for (int i = 1; i <= InteractRetry.MaxTries; i++)
            Assert.True(retry.Due(start.AddSeconds(10 + 4 * i), occupied: false));
        Assert.Throws<Questionable.Controller.Steps.TaskException>(() => retry.Due(start.AddMinutes(5), occupied: false));
    }

    [Theory]
    [InlineData(EInteractionType.Interact, true, true, 11, true)] // 1065
    [InlineData(EInteractionType.Interact, true, true, 5, false)]
    [InlineData(EInteractionType.Interact, true, false, 11, false)]
    [InlineData(EInteractionType.Interact, false, true, 11, false)]
    [InlineData(EInteractionType.AcceptQuest, true, true, 11, false)]
    public void UsedObject_IsLeftOut(EInteractionType type, bool isObject, bool hasOthers, int seconds, bool expected) =>
        Assert.Equal(expected, Interact.IsUsedUp(new(2002447, null, type, HasOthers: hasOthers), isObject, TimeSpan.FromSeconds(seconds)));

    [Fact]
    public void Others_AreOtherObjects()
    {
        QuestStep first = new() { DataId = 1 };
        Assert.False(Interact.HasOthers(new() { Steps = [first, new() { DataId = 1 }, new()] }, first));
        Assert.True(Interact.HasOthers(new() { Steps = [first, new() { DataId = 2 }] }, first));
    }

    [Theory]
    [InlineData(0, 30)]
    [InlineData(1, 60)]
    [InlineData(4, 480)]
    [InlineData(9, 480)]
    public void DetourBackoff_DoublesUpToEightHours(int failures, int minutes) =>
        Assert.Equal(TimeSpan.FromMinutes(minutes), Questionable.Controller.Steps.Shared.BetweenQuests.Backoff.Delay(failures));

    [Fact]
    public void DetourBackoff_PerCharacter()
    {
        ulong character = 1;
        var backoff = new Questionable.Controller.Steps.Shared.BetweenQuests.Backoff(() => character);
        backoff.Failed();
        Assert.True(backoff.Waiting);
        character = 2;
        Assert.False(backoff.Waiting);
        backoff.Rest(TimeSpan.FromMinutes(1));
        Assert.True(backoff.Waiting);
        backoff.Rest(TimeSpan.Zero);
        Assert.False(backoff.Waiting);
    }

    [Theory]
    [InlineData(Questionable.Model.Questing.EInteractionType.CompleteQuest, true, true)]
    [InlineData(Questionable.Model.Questing.EInteractionType.CompleteQuest, false, false)]
    [InlineData(Questionable.Model.Questing.EInteractionType.AcceptQuest, true, false)]
    public void PreventCompletion_SkipsTurnInExtras(Questionable.Model.Questing.EInteractionType type, bool prevent, bool expected)
    {
        Configuration configuration = new();
        configuration.Advanced.PreventQuestCompletion = prevent;

        Assert.Equal(expected, Say.IsPreventedTurnIn(new() { InteractionType = type }, configuration));
    }

    [Theory]
    [InlineData(false, true, false, 0, false)]
    [InlineData(true, true, false, 0, true)]
    [InlineData(true, false, false, 0, false)]
    [InlineData(true, false, true, 5, true)]
    // Better a refused try than standing there for good.
    [InlineData(true, true, false, 20, false)]
    public void InCombat_WaitsToTalk(bool inCombat, bool isNpc, bool refused, int seconds, bool expected) =>
        Assert.Equal(expected, Interact.WaitsForPeace(inCombat, isNpc, refused, TimeSpan.FromSeconds(seconds)));

    [Theory]
    [InlineData(true, true, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void TooFar_FightsFirstInCombat(bool tooFar, bool inCombat, bool fights) =>
        Assert.Equal(fights, Interact.Executor.FightsFirst(tooFar, inCombat));

    [Fact]
    public void Mounted_UnmountsFirst()
    {
        Assert.True(Interact.ShouldUnmount(mounted: true, isGatheringPoint: false, tries: 0));
    }

    [Fact]
    public void OnFoot_InteractsAtOnce()
    {
        Assert.False(Interact.ShouldUnmount(mounted: false, isGatheringPoint: false, tries: 0));
    }

    [Fact]
    public void GatheringPoint_KeepsMount()
    {
        Assert.False(Interact.ShouldUnmount(mounted: true, isGatheringPoint: true, tries: 0));
    }

    [Fact]
    public void StuckOnMount_GivesUp()
    {
        Assert.True(Interact.ShouldUnmount(mounted: true, isGatheringPoint: false, Interact.MaxUnmountTries - 1));
        Assert.False(Interact.ShouldUnmount(mounted: true, isGatheringPoint: false, Interact.MaxUnmountTries));
    }

    [Theory]
    [InlineData(EInteractionType.Interact, 2, true)]
    [InlineData(EInteractionType.Interact, 7, false)]
    [InlineData(EInteractionType.None, 0, false)]
    public void MissingObject_IsAwaited(EInteractionType type, int seconds, bool expected) =>
        Assert.Equal(expected, Interact.WaitsForObject(type, TimeSpan.FromSeconds(seconds)));
}
