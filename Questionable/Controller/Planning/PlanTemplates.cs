using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Ready-made lists of goals to start from.
internal static class PlanTemplates
{
    internal enum ESection
    {
        Everything,
        Story,
        CombatJobs,
        Professions,
        Unlock,
        Quests,
        Routine,
        Money,
        Logs,
    }

    internal sealed record Template(ESection Section, string Name, string Explanation, Func<List<PlanGoal>> Goals);

    public static string NameOf(ESection section) => section switch
    {
        ESection.Everything => _L("Everything"),
        ESection.Story => _L("Story"),
        ESection.CombatJobs => _L("Level combat jobs"),
        ESection.Professions => _L("Level professions"),
        ESection.Unlock => _L("Unlock"),
        ESection.Quests => _L("Side quests"),
        ESection.Routine => _L("Daily and weekly"),
        ESection.Money => _L("Gil, scrips and tomestones"),
        _ => _L("Logs and collections"),
    };

    public static IEnumerable<Template> In(ESection section) => All.Where(x => x.Section == section);

    public static IReadOnlyList<Template> All { get; } =
    [
        new(ESection.Everything, _L("Everything in the game"), _L("The day's and week's duties first, then the story, all unlocks, job quests, every job and profession to the level you pick, all side quests and the logs. It takes weeks. Turn on 'Start over when everything is done' in the options below, so that the daily goals come back each day."),
            () =>
            [
                .. Daily(), .. Weekly(), new() { Kind = EGoal.Treasure }, new() { Kind = EGoal.Story },
                Quests("DutyUnlocks"), Quests("JobUnlocks"), Quests("CustomDeliveries"), new() { Kind = EGoal.Aetherytes }, new() { Kind = EGoal.HuntingLog },
                Level(EJobGroup.All), .. JobQuests(), Quests(null), new() { Kind = EGoal.Sightseeing },
            ]),
        new(ESection.Everything, _L("Level everything"), _L("All jobs and professions to the level you pick, each with its own quests on the way. Combat jobs one after the other, then crafters and gatherers. New jobs are unlocked and get a gearset first, as far as the story allows."),
            () => [Level(EJobGroup.All), .. JobQuests()]),

        new(ESection.Story, _L("Story overnight"), _L("Quests all night, and levels in dungeons whenever the story needs it. After the story come the dungeon unlocks."),
            () => [new() { Kind = EGoal.Story }, new() { Kind = EGoal.SideQuests }]),
        new(ESection.Story, _L("Story and unlocks"), _L("The story, then whatever it opened up: dungeons, trials and raids, jobs and aetherytes."),
            () => [new() { Kind = EGoal.Story }, Quests("DutyUnlocks"), Quests("JobUnlocks"), new() { Kind = EGoal.Aetherytes }]),

        new(ESection.CombatJobs, _L("Level up"), _L("Levels your current job in dungeons and FATEs."),
            () => [new() { Kind = EGoal.LevelJob }]),
        new(ESection.CombatJobs, _L("All combat jobs"), _L("One after the other to the level you pick, with their job quests on the way, the furthest one first. New jobs are unlocked and get a gearset first, as far as the story allows."),
            () => [Level(EJobGroup.Fighters), Quests(PriorityPresets.FighterQuestsKey)]),
        .. new[] { EJobGroup.Tanks, EJobGroup.Healers, EJobGroup.Melee, EJobGroup.Ranged, EJobGroup.Casters }.Select(x => new Template(ESection.CombatJobs, JobGroups.TitleOf(x),
            _L("One after the other to the level you pick, the furthest one first. New jobs are unlocked and get a gearset first, as far as the story allows."), () => [Level(x)])),

        new(ESection.CombatJobs, _L("Best gear"), _L("The best gear your current job can get by itself: job quests, vendors, seals, tomestones, crafting and dungeons."),
            () => [new() { Kind = EGoal.Gear }]),

        new(ESection.Professions, _L("All professions"), _L("The quests of all crafters and gatherers, and all of them to the level you pick, the lowest one first. New ones are unlocked and get a gearset first, as far as the story allows."),
            () => [Quests(PriorityPresets.CrafterQuestsKey), Quests(PriorityPresets.GathererQuestsKey), Level(EJobGroup.Professions)]),
        new(ESection.Professions, _L("All crafters"), _L("Their quests, and all of them to the level you pick by crafting. Buys and gathers the materials."),
            () => [Quests(PriorityPresets.CrafterQuestsKey), Level(EJobGroup.Crafters)]),
        new(ESection.Professions, _L("All gatherers"), _L("Their quests, and all of them to the level you pick. Miner and Botanist gather, and Fisher takes the ocean fishing boat every two hours."),
            () => [Quests(PriorityPresets.GathererQuestsKey), Level(EJobGroup.Gatherers)]),

        new(ESection.Unlock, _L("Unlock everything"), _L("One expansion after the other: dungeons, trials and raids, aether currents for flying, aetherytes, jobs and Custom Deliveries. Then Grand Company ranks with their hunting logs."),
            () => [.. GoalExpansion.All.SelectMany(QuestsAndAetherytes), new() { Kind = EGoal.HuntingLog }]),

        new(ESection.Quests, _L("All side quests"), _L("Every side quest that can run by itself, the lowest level first."), () => [Quests(null)]),
        new(ESection.Quests, _L("All job quests"), _L("The quests of all combat jobs, crafters and gatherers. They open up with your levels."), () => [.. JobQuests()]),

        new(ESection.Routine, _L("Daily routine"), _L("Society dailies, Cactpot tickets, hunt bills, Grand Company supplies, Custom Deliveries, Wondrous Tails and the week's tomestones, then quests."),
            () => [.. Daily(), .. Weekly(), new() { Kind = EGoal.Story }]),
        new(ESection.Routine, _L("Only the day's"), _L("Society dailies, Cactpot tickets, hunt bills and Grand Company supplies."), Daily),
        new(ESection.Routine, _L("Only the week's"), _L("Custom Deliveries, Wondrous Tails and the week's tomestones."), Weekly),

        new(ESection.Money, _L("Scrips"), _L("Collectables with your best crafter and your best gatherer, until you can't hold more scrips. Add a goal that buys items to spend them."),
            () => [new() { Kind = EGoal.Collectables, Jobs = EJobGroup.Crafters }, new() { Kind = EGoal.Collectables, Jobs = EJobGroup.Gatherers }]),
        new(ESection.Money, _L("Gil"), _L("Levequests with your best crafter, treasure maps and hunt bills."),
            () => [new() { Kind = EGoal.Leves, Jobs = EJobGroup.Crafters }, new() { Kind = EGoal.Treasure }, new() { Kind = EGoal.Hunts }]),
        new(ESection.Money, _L("Tomestones"), _L("The week's tomestones from dungeons with NPCs."), () => [new() { Kind = EGoal.Tomestones }]),

        new(ESection.Logs, _L("All logs"), _L("Aetherytes, hunting logs with the Grand Company ranks, and the sightseeing log."),
            () => [new() { Kind = EGoal.Aetherytes }, new() { Kind = EGoal.HuntingLog }, new() { Kind = EGoal.Sightseeing }]),
        new(ESection.Logs, _L("Hunting logs"), _L("The hunting logs of your class and your Grand Company, and its ranks."), () => [new() { Kind = EGoal.HuntingLog }]),
        new(ESection.Logs, _L("Sightseeing log"), _L("Every spot of the sightseeing log, at the right time and in the right weather."), () => [new() { Kind = EGoal.Sightseeing }]),
        new(ESection.Logs, _L("Aetherytes"), _L("Every aetheryte and aethernet shard you are missing."), () => [new() { Kind = EGoal.Aetherytes }]),
    ];

    private static List<PlanGoal> Daily() =>
        [new() { Kind = EGoal.Dailies }, new() { Kind = EGoal.Cactpot }, new() { Kind = EGoal.Hunts }, new() { Kind = EGoal.Supply }];

    private static List<PlanGoal> Weekly() =>
        [new() { Kind = EGoal.Deliveries }, new() { Kind = EGoal.WondrousTails }, new() { Kind = EGoal.Tomestones }];

    private static List<PlanGoal> JobQuests() =>
        [Quests(PriorityPresets.FighterQuestsKey), Quests(PriorityPresets.CrafterQuestsKey), Quests(PriorityPresets.GathererQuestsKey)];

    private static PlanGoal Level(EJobGroup jobs) => new() { Kind = EGoal.LevelJob, Jobs = jobs };

    public static List<PlanGoal> SideQuests(EExpansionVersion expansion) => [Quests(null, GoalExpansion.ToSetting(expansion))];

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

    // Null: any side quest.
    private static PlanGoal Quests(string? preset, int expansion = 0) =>
        new() { Kind = EGoal.SideQuests, Preset = preset == null ? SideQuestGoal.AnyQuest : PriorityPresets.BuiltInPrefix + preset, Expansion = expansion };
}
