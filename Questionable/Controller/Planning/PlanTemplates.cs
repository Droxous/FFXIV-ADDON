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
        new(_L("Daily routine"), _L("Society dailies, Cactpot tickets, hunt bills, Grand Company supplies, Custom Deliveries, Wondrous Tails and the week's tomestones, then quests."),
            () =>
            [
                new() { Kind = EGoal.Dailies }, new() { Kind = EGoal.Cactpot }, new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Supply },
                new() { Kind = EGoal.Deliveries }, new() { Kind = EGoal.WondrousTails }, new() { Kind = EGoal.Tomestones }, new() { Kind = EGoal.Story },
            ]),
        new(_L("Level up"), _L("Levels your current job to 100 in dungeons and FATEs."),
            () => [new() { Kind = EGoal.LevelJob }]),
        new(_L("Unlock everything"), _L("One expansion after the other: dungeons, trials and raids, aether currents for flying, aetherytes, jobs and Custom Deliveries. Then Grand Company ranks with their hunting logs."),
            () => [.. GoalExpansion.All.SelectMany(QuestsAndAetherytes), new() { Kind = EGoal.HuntingLog }]),
    ];

    // The hunting logs end at level 50.
    public static List<PlanGoal> Unlocks(EExpansionVersion expansion) => expansion == EExpansionVersion.ARealmReborn
        ? [.. QuestsAndAetherytes(expansion), new() { Kind = EGoal.HuntingLog }]
        : QuestsAndAetherytes(expansion);

    private static List<PlanGoal> QuestsAndAetherytes(EExpansionVersion expansion)
    {
        int only = GoalExpansion.ToSetting(expansion);
        List<PlanGoal> goals = [Quests("DutyUnlocks", only)];
        // Flying in the first zones comes with the story.
        if (expansion != EExpansionVersion.ARealmReborn)
            goals.Add(Quests($"{PriorityPresets.CurrentsKey}{(int)expansion}", only));
        goals.Add(new() { Kind = EGoal.Aetherytes, Expansion = only });
        goals.Add(Quests("JobUnlocks", only));
        if (expansion != EExpansionVersion.ARealmReborn)
            goals.Add(Quests("CustomDeliveries", only));
        return goals;
    }

    private static PlanGoal Quests(string preset, int expansion) =>
        new() { Kind = EGoal.SideQuests, Preset = PriorityPresets.BuiltInPrefix + preset, Expansion = expansion };
}
