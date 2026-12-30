using ECommons.ExcelServices;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

internal static class GoalNames
{
    public static string Of(EGoal kind) => kind switch
    {
        EGoal.Story => _L("Quests"),
        EGoal.LevelJob => _L("Level a job"),
        EGoal.Dungeon => _L("Dungeon"),
        EGoal.Fates => _L("FATEs"),
        EGoal.Hunts => _L("Hunt bills"),
        EGoal.Dailies => _L("Society dailies"),
        EGoal.Deliveries => _L("Custom Deliveries"),
        EGoal.Gather => _L("Gather items"),
        EGoal.Fish => _L("Catch fish"),
        EGoal.Craft => _L("Craft items"),
        EGoal.Leves => _L("Levequests"),
        EGoal.Cactpot => _L("Cactpot tickets"),
        EGoal.Treasure => _L("Treasure maps"),
        EGoal.SideQuests => _L("Side quests"),
        EGoal.Tomestones => _L("Weekly tomestones"),
        EGoal.HuntingLog => _L("Hunting logs"),
        EGoal.Aetherytes => _L("Aetherytes"),
        EGoal.Buy => _L("Buy items"),
        EGoal.WondrousTails => _L("Wondrous Tails"),
        EGoal.Supply => _L("Grand Company missions"),
        EGoal.Collectables => _L("Collectables"),
        EGoal.Sightseeing => _L("Sightseeing log"),
        EGoal.OceanFishing => _L("Ocean fishing"),
        EGoal.Gear => _L("Better gear"),
        _ => _L("Command"),
    };

    public static string Explain(EGoal kind) => kind switch
    {
        EGoal.Story => _L("Your priority quests, then the story, like the Start button."),
        EGoal.LevelJob => _L("Runs the best dungeon you can do with NPCs again and again, and FATEs where none fits. Miner and Botanist gather, crafters craft, and Fisher goes ocean fishing. Wears better gear and repairs in between.") + " " +
                          _L("Levels one job, or all combat jobs and professions."),
        EGoal.Dungeon => _L("Runs one dungeon with Duty Support as often as you like."),
        EGoal.Fates => _L("Travels between zones for your level and joins FATEs."),
        EGoal.Hunts => _L("Picks up mark bills and hunts what is on them."),
        EGoal.Dailies => _L("Today's quests of the allied societies ticked in Journal Progress."),
        EGoal.Gather => _L("Gathers an item with Gather & Chill until you have as many as you want."),
        EGoal.Fish => _L("Catches a fish with Feesh until you have as many as you want."),
        EGoal.Craft => _L("Crafts an item with Artisan until you have as many as you want. Buys and gathers what is missing, and crafts the parts."),
        EGoal.Leves => _L("Takes levequests for a job, does them and hands them in, until your allowances run out. Fighters fight for them, the others craft, gather or fish what they want."),
        EGoal.Cactpot => _L("Plays the day's three Mini Cactpot tickets at the Gold Saucer. Once a week it also collects your Jumbo Cactpot prizes and buys three new tickets with random numbers."),
        EGoal.Treasure => _L("Opens the treasure maps in your bags that one player can do, and gathers a new one every 18 hours with Gather & Chill. Digs, fights the guards and takes the loot."),
        EGoal.SideQuests => _L("Unlocks dungeons, flying, jobs and more, or does any side quest for your level. Does what is needed first as well."),
        EGoal.Tomestones => _L("Runs the best dungeon at the highest level with NPCs until you have this week's tomestones."),
        EGoal.HuntingLog => _L("Fills the hunting log of your class and of your Grand Company, dungeon enemies included, and applies for the next company rank when you have the seals."),
        EGoal.Aetherytes => _L("Attunes to every aetheryte and aethernet shard you are missing, in all zones you can teleport to."),
        EGoal.Buy => _L("Buys an item with Knightshopper until you have as many as you want, or whenever a currency is nearly full. Pays with gil, seals, tomestones, scrips and more."),
        EGoal.WondrousTails => _L("Gets the week's journal from Khloe in Idyllshire, runs its duties that you can do alone, collects the stickers and hands the full journal in."),
        EGoal.Supply => _L("The day's supply and provisioning missions of your Grand Company: crafts and gathers what they ask for and hands it in for EXP and seals."),
        EGoal.Collectables => _L("Crafts or gathers collectables for your level and trades them in for scrips and EXP."),
        EGoal.Sightseeing => _L("Goes to the spots of the sightseeing log and does their emotes. Waits for the right time of day and weather where a spot needs them."),
        EGoal.OceanFishing => _L("Takes the ocean fishing boat with Feesh, which leaves every two hours. Goals further down the list go on in between and make way in time, so put it near the top."),
        EGoal.Gear => _L("Gets a job to the item level you pick: job quests and their gear, vendors, company seals, tomestones, crafting, and dungeons with NPCs. Spends at most a tenth of your gil at a time, and buys only when buying gear is on in the settings."),
        EGoal.Deliveries => _L("This week's deliveries for the NPCs ticked in Journal Progress, through Satisfy."),
        _ => _L("Runs chat commands and leaves your character to another plugin for a while."),
    };

    public static string Of(PlanGoal goal) => goal.Kind switch
    {
        EGoal.LevelJob when goal.Jobs != EJobGroup.None => _LF("Level {0} to {1}", JobGroups.NameOf(goal.Jobs), goal.Level),
        EGoal.LevelJob => _LF("Level {0} to {1}", goal.JobId == 0 ? _L("current job") : ((Job)goal.JobId).ToString(), goal.Level),
        EGoal.Dungeon when goal.DutyId != 0 && goal.ItemId != 0 => _LF("{0} until you have {1}x {2}", TerritoryData.CfcName(goal.DutyId) ?? Of(goal.Kind), Math.Max(1, goal.ItemCount), Svc.Data.ItemName(goal.ItemId)),
        EGoal.Dungeon when goal.DutyId != 0 => TerritoryData.CfcName(goal.DutyId) ?? Of(goal.Kind),
        EGoal.Gather when goal.ItemId != 0 => _LF("Gather {0}x {1}", goal.ItemCount, Svc.Data.ItemName(goal.ItemId)),
        EGoal.Fish when goal.ItemId != 0 => _LF("Catch {0}x {1}", goal.ItemCount, Svc.Data.ItemName(goal.ItemId)),
        EGoal.Craft when goal.ItemId != 0 => _LF("Craft {0}x {1}", goal.ItemCount, Svc.Data.ItemName(goal.ItemId)),
        EGoal.Buy when goal.ItemId != 0 && BuyGoal.Spends(goal) => _LF("Spend on {0}", Svc.Data.ItemName(goal.ItemId)),
        EGoal.Buy when goal.ItemId != 0 => _LF("Buy {0}x {1}", goal.ItemCount, Svc.Data.ItemName(goal.ItemId)),
        EGoal.Collectables => _LF("Collectables with {0}", goal.JobId == 0 ? _L("current job") : ((Job)goal.JobId).ToString()),
        EGoal.HuntingLog when goal.JobId != 0 => _LF("Hunting logs with {0}", (Job)goal.JobId),
        EGoal.Gear => goal.ItemLevel > 0
            ? _LF("Gear for {0} to item level {1}", goal.JobId == 0 ? _L("current job") : ((Job)goal.JobId).ToString(), goal.ItemLevel)
            : _LF("Best gear for {0}", goal.JobId == 0 ? _L("current job") : ((Job)goal.JobId).ToString()),
        EGoal.Leves => _LF("Levequests for {0}", goal.JobId == 0 ? _L("current job") : ((Job)goal.JobId).ToString()),
        EGoal.SideQuests or EGoal.Aetherytes when GoalExpansion.NameOf(goal) is { } expansion => $"{ListOf(goal) ?? Of(goal.Kind)} ({expansion})",
        EGoal.SideQuests => ListOf(goal) ?? Of(goal.Kind),
        EGoal.Command when goal.Command.Length > 0 => goal.Command.Split('\n')[0].Trim(),
        _ => Of(goal.Kind),
    };

    // Several goals can be side quests, so the list tells them apart.
    private static string? ListOf(PlanGoal goal)
    {
        if (goal.Kind != EGoal.SideQuests)
            return null;
        if (goal.Preset.StartsWith(PriorityPresets.CustomPrefix, StringComparison.Ordinal))
            return goal.Preset[PriorityPresets.CustomPrefix.Length..];
        if (goal.Preset.Length == 0)
            return _L("Any side quest");
        if (!goal.Preset.StartsWith(PriorityPresets.BuiltInPrefix, StringComparison.Ordinal))
            return null;

        return goal.Preset[PriorityPresets.BuiltInPrefix.Length..] switch
        {
            PriorityPresets.DutyUnlocksKey => _L("Dungeon, trial and raid unlocks"),
            "JobUnlocks" => _L("Unlock all jobs"),
            PriorityPresets.FighterQuestsKey => _L("Quests of all combat jobs"),
            PriorityPresets.CrafterQuestsKey => _L("Quests of all crafters"),
            PriorityPresets.GathererQuestsKey => _L("Quests of all gatherers"),
            "CustomDeliveries" => Of(EGoal.Deliveries),
            // Which one of them is only clear from the expansion.
            var key when goal.Expansion != 0 && key.StartsWith(PriorityPresets.CurrentsKey, StringComparison.Ordinal) => _T<Lumina.Excel.Sheets.Addon>(2445),
            _ => null,
        };
    }
}
