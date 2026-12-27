// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Data;
using Questionable.Functions;
using Questionable.Model.Questing;
using Xunit;
using static Questionable.Controller.Steps.Activities.LeveFight;

namespace Questionable.Tests.Steps;

public sealed class LeveFightTests
{
    [Theory]
    [InlineData(25, true, false, false, nameof(ELead.Fetch))]
    [InlineData(10, true, false, false, nameof(ELead.Wait))]
    [InlineData(10, false, false, false, nameof(ELead.Call))]
    [InlineData(10, false, false, true, nameof(ELead.Fetch))]
    [InlineData(2, false, false, false, nameof(ELead.Lead))]
    [InlineData(2, false, true, false, nameof(ELead.Wait))]
    [InlineData(10, false, true, false, nameof(ELead.Call))]
    public void Lead_NextMove(float gap, bool isMoving, bool atGoal, bool wasIgnored, string expected) =>
        Assert.Equal(expected, NextLead(gap, isMoving, atGoal, wasIgnored).ToString());

    [Theory]
    [InlineData(50, 0, 50)]
    [InlineData(50, 3, 50)]
    [InlineData(50, 4, 40)]
    [InlineData(50, 40, 10)]
    [InlineData(5, 8, 5)]
    public void Calm_TriesWithLessHealth(int percent, int tries, int expected) => Assert.Equal(expected, CalmBelow(percent, tries));

    [Theory]
    [InlineData(Job.WAR, LeveFunctions.EMenu.Battlecraft)]
    [InlineData(Job.CUL, LeveFunctions.EMenu.Tradecraft)]
    [InlineData(Job.MIN, LeveFunctions.EMenu.Fieldcraft)]
    [InlineData(Job.FSH, LeveFunctions.EMenu.Fieldcraft)]
    internal void Menu_FitsTheJob(Job job, LeveFunctions.EMenu expected) => Assert.Equal(expected, LeveTake.MenuOf(job));

    [Theory]
    [InlineData(220, EInteractionType.Instruction, true)]
    [InlineData(220, EInteractionType.Interact, false)]
    [InlineData(2106, EInteractionType.Instruction, false)]
    public void TrialStep_OnlyTheInstruction(ushort quest, EInteractionType type, bool expected) =>
        Assert.Equal(expected, TrialLeves.IsStep(new QuestId(quest), new QuestStep { InteractionType = type }));
}
