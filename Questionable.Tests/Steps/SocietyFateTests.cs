// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Questionable.Data;
using Questionable.Model.Questing;
using Xunit;
using Option = Questionable.Controller.Planning.FatePick.Option;

namespace Questionable.Tests.Steps;

public sealed class SocietyFateTests
{
    private static (Option, float) Fate(ushort id, float fromSpot = 50, int progress = 0, bool collects = false) =>
        (new(id, "", 45, progress, 800, false, 50, collects), fromSpot);

    [Fact]
    public void Wanted_ComesFirst() => Assert.Equal((ushort)1, SocietyFate.Pick([Fate(2), Fate(1, 500, 95)], 1, 50, _ => true));

    [Fact]
    public void Others_OnlyCloseBy()
    {
        Assert.Equal((ushort)3, SocietyFate.Pick([Fate(2, 900), Fate(3), Fate(4, collects: true)], 1, 50, _ => false));
        Assert.Null(SocietyFate.Pick([Fate(3)], 1, 50, _ => true));
        Assert.Null(SocietyFate.Pick([], 1, 50, _ => false));
    }

    [Fact]
    public void Clock_RedoneStepKeepsWaiting()
    {
        FateClock clock = new(TimeSpan.FromMinutes(20));
        DateTime start = new(2026, 1, 1, 12, 0, 0, DateTimeKind.Local);
        Assert.False(clock.IsOver(1, start));
        Assert.False(clock.IsOver(1, start.AddMinutes(19)));
        Assert.True(clock.IsOver(1, start.AddMinutes(21)));
        Assert.False(clock.IsOver(2, start.AddMinutes(21)));
        Assert.False(clock.IsOver(1, start.AddHours(24)));
        Assert.False(clock.IsOver(1, start.AddHours(24).AddMinutes(19)));
    }

    [Theory]
    [InlineData(1245, EEnemySpawnType.FateEnemies, true)]
    [InlineData(1245, EEnemySpawnType.OverworldEnemies, false)]
    [InlineData(1246, EEnemySpawnType.FateEnemies, false)]
    public void Step_OnlyForTheseQuests(ushort quest, EEnemySpawnType type, bool expected) =>
        Assert.Equal(expected, SocietyFates.IsStep(new QuestId(quest),
            new QuestStep { InteractionType = EInteractionType.Combat, EnemySpawnType = type, Position = new() }));
}
