// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.Game;
using Questionable.Controller.Steps;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using Questionable.Data;
using Questionable.Model.Questing;
using Questionable.Tests.TestData;
using Xunit;
using Stack = Questionable.Functions.MateriaBag.Stack;

namespace Questionable.Tests.Steps;

public sealed class MeldTests
{
    [Theory]
    [InlineData(20, MeldQuests.AnyMateria, 2u)]
    [InlineData(50, MeldQuests.AnyMateria, 2u)]
    [InlineData(50, 4u, 4u)]
    [InlineData(20, 4u, null)]
    [InlineData(50, 9u, null)]
    [InlineData(10, MeldQuests.AnyMateria, null)]
    public void Pick_CheapestThatFits(int gearLevel, uint wanted, uint? expected) =>
        Assert.Equal(expected, Functions.MateriaBag.Pick([new(1, 15, 1), new(2, 15, 5), new(3, 30, 9), new(4, 45, 1), new(5, 15, 0)], gearLevel, wanted));

    [Theory]
    [InlineData(InventoryType.Inventory3, "Inventory")]
    [InlineData(InventoryType.ArmoryOffHand, "ArmouryWeapon")]
    [InlineData(InventoryType.ArmoryRings, "ArmouryWristRing")]
    [InlineData(InventoryType.ArmoryBody, "ArmouryHeadBodyHands")]
    public void Tab_FitsThePlace(InventoryType place, string expected) => Assert.Equal(expected, Meld.TabOf(place).ToString());

    [Theory]
    [InlineData(142, true)]
    [InlineData(357, false)]
    public void ManualStep_OnlyMeldQuestsMoveOn(ushort id, bool melds)
    {
        var (quest, sequence, step) = QuestTestData.FactoryContext(new QuestId(id), 255,
            new QuestStep { InteractionType = EInteractionType.WaitForManualProgress });
        ITask[] tasks = [.. new WaitAtEnd.Factory(null!, null!, null!, null!, null!, null!, null!).CreateAllTasks(quest, sequence, step)];

        Assert.Equal(!melds, tasks[0] is WaitAtEnd.StepOrSequence);
    }

    [Fact]
    public void Gear_IsTheCraftBefore()
    {
        QuestStep meld = new() { InteractionType = EInteractionType.WaitForManualProgress };
        QuestSequence sequence = new()
        {
            Sequence = 1,
            Steps =
            [
                new() { InteractionType = EInteractionType.Craft, ItemId = 1 },
                new() { InteractionType = EInteractionType.Craft, ItemId = 2 },
                meld,
                new() { InteractionType = EInteractionType.Craft, ItemId = 3 },
            ],
        };

        Assert.Equal(2u, MeldQuests.GearFor(sequence, meld)?.ItemId);
    }
}
