// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Planning;

// Crafting outside a quest. The craft step wants one, so it gets an empty one; it buys and gathers the materials itself.
internal static class CraftOrder
{
    internal static List<ITask> Tasks(Job job, uint itemId, int until, string name, bool switchJob)
    {
        QuestStep step = new() { InteractionType = EInteractionType.Craft, ItemId = itemId, ItemCount = until };
        UnlockLinkId id = new(0);
        Quest quest = new()
        {
            Id = id,
            Root = new() { QuestSequence = [new() { Sequence = 0, Steps = [step] }] },
            Info = new UnlockLinkQuestInfo(id, name, 0),
            Source = Quest.ESource.Assembly,
        };

        List<ITask> tasks = switchJob ? [new SwitchClassJob.Task(job), new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay()] : [];
        tasks.AddRange([new MountStep.UnmountTask(), new Craft.WaitTask(), new Craft.Task(quest, 0, step)]);
        return tasks;
    }
}
