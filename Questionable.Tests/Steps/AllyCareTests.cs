// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Questionable.Controller.Recovery;
using Questionable.Controller.Steps.Interactions;
using Questionable.Functions;
using Questionable.Model.Questing;
using System.Numerics;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class AllyCareTests
{
    private static readonly DateTime Now = new(2026, 1, 1);

    [Theory]
    [InlineData(0.9f, 0.9f, 0, false)]
    [InlineData(0.5f, 0.9f, 0, true)]
    [InlineData(0.9f, 0.9f, 1, true)]
    [InlineData(0.1f, 0.35f, 1, false)]
    [InlineData(0.1f, 0.35f, 2, true)]
    public void Help_DependsOnHealth(float ally, float own, int lost, bool expected) =>
        Assert.Equal(expected, Allies.NeedHelp(ally, own, new(AllyLosses: lost)));

    [Fact]
    public void Killers_ComeFirst() =>
        Assert.Equal([(7u, 90u), (3u, 10u), (3u, 50u)],
            AllyCare.Order([(3u, 50u), (7u, 90u), (3u, 10u)], [7], x => x.Item1, x => x.Item2));

    [Fact]
    public void VanishedEnemy_MeansLost()
    {
        LossWatch watch = new();
        watch.See(1, dead: false);
        watch.See(2, dead: false);
        watch.See(1, dead: true);
        Assert.True(watch.IsLost);

        watch.See(2, dead: true);
        Assert.False(watch.IsLost);
    }

    [Fact]
    public void LostFights_CountPerSequence()
    {
        LostFights fights = new();
        Assert.Equal(1, fights.Add(new QuestId(939), 1));
        Assert.Equal(2, fights.Add(new QuestId(939), 1));
        Assert.Equal(2, fights.Count(new QuestId(939), 1));
        Assert.Equal(0, fights.Count(new QuestId(939), 2));
        Assert.Equal(1, fights.Add(new QuestId(940), 1));
    }

    [Fact]
    public void UnhurtEnemy_GivenBack()
    {
        PickWatch watch = new();
        Assert.True(watch.MayFight(1, 100, Now));
        Assert.True(watch.MayFight(1, 90, Now.AddSeconds(7)));
        Assert.True(watch.MayFight(1, 90, Now.AddSeconds(14)));
        Assert.False(watch.MayFight(1, 90, Now.AddSeconds(16)));
        Assert.False(watch.MayFight(2, 50, Now.AddSeconds(20)));
        Assert.True(watch.MayFight(2, 50, Now.AddSeconds(47)));
    }

    [Fact]
    public void StepOut_EndsFarEnough()
    {
        StepOut stepOut = new(Vector3.Zero);
        Assert.Equal(60, stepOut.Next(Vector3.Zero)!.Value.Length(), 0.01f);
        Assert.Null(stepOut.Next(new(0, 20, 50)));
        for (int i = 0; i < 7; i++)
            Assert.NotNull(stepOut.Next(new(5, 0, 5)));
        Assert.Null(stepOut.Next(new(5, 0, 5)));
    }

    [Theory]
    [InlineData(false, null, "The fight was over, but")]
    [InlineData(true, null, "The fight was lost. ")]
    [InlineData(true, "Haurchefant", "The fight was lost, probably because Haurchefant")]
    public void Loss_SaysWhy(bool lost, string? fallen, string start) =>
        Assert.StartsWith(start, Combat.Executor.Describe(lost, fallen), StringComparison.Ordinal);

    [Theory]
    [InlineData(EEnemySpawnType.AutoOnEnterArea, true)]
    [InlineData(EEnemySpawnType.AfterInteraction, true)]
    [InlineData(EEnemySpawnType.OverworldEnemies, false)]
    [InlineData(EEnemySpawnType.FinishCombatIfAny, false)]
    public void OnlyQuestFights_StartAgain(EEnemySpawnType type, bool expected) =>
        Assert.Equal(expected, Combat.Executor.CanStartAgain(type));
}
