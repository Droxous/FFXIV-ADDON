// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Ready-made lists of goals to start from.
internal static class PlanTemplates
{
    internal sealed record Template(string Name, string Explanation, Func<List<PlanGoal>> Goals);

    public static IReadOnlyList<Template> All { get; } =
    [
        new(_L("Story overnight"), _L("Quests all night, and levels in dungeons whenever the story needs it. After the story come the dungeon unlocks."),
            () => [new() { Kind = EGoal.Story }, new() { Kind = EGoal.SideQuests }]),
        new(_L("Daily routine"), _L("Society dailies, Cactpot tickets, hunt bills, Custom Deliveries and the week's tomestones, then quests."),
            () =>
            [
                new() { Kind = EGoal.Dailies }, new() { Kind = EGoal.Cactpot }, new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Deliveries },
                new() { Kind = EGoal.Tomestones }, new() { Kind = EGoal.Story },
            ]),
        new(_L("Level up"), _L("Levels your current job to 100 in dungeons and FATEs."),
            () => [new() { Kind = EGoal.LevelJob }]),
        new(_L("Unlock everything"), _L("Dungeons, aether currents for flying, all jobs and Custom Deliveries."),
            () =>
            [
                Quests("DutyUnlocks"), Quests("AetherCurrents1"), Quests("AetherCurrents2"), Quests("AetherCurrents3"),
                Quests("AetherCurrents4"), Quests("AetherCurrents5"), Quests("JobUnlocks"), Quests("CustomDeliveries"),
            ]),
    ];

    private static PlanGoal Quests(string preset) => new() { Kind = EGoal.SideQuests, Preset = PriorityPresets.BuiltInPrefix + preset };
}
