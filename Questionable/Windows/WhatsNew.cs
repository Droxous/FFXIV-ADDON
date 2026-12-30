namespace Questionable.Windows;

// Add new entries at the end, with the version that ships them.
internal static class WhatsNew
{
    internal sealed record Entry(Version Version, Func<string> Title, Func<string> Text, Toggle? Toggle = null);

    internal sealed record Toggle(Func<string> Label, Func<Configuration, bool> Get, Action<Configuration, bool> Set, bool Switch = true);

    private static readonly Version Rewrite = new(16, 0, 0, 0);
    private static readonly Version Added = new(16, 0, 0, 3);

    private static readonly Version Fork = new(17, 0, 0, 0);
    private static readonly Version Shopping = new(17, 15, 0, 0);
    private static readonly Version Tests = new(17, 27, 0, 0);
    private static readonly Version Exchanges = new(17, 28, 0, 0);

    internal static string Current { get; } = typeof(WhatsNew).Assembly.GetName().Version!.ToString(4);

    internal static IReadOnlyList<Entry> Entries { get; } =
    [
        new(Rewrite,
            () => _L("Reward mail is claimed for you"),
            () => _L("Between quests, Questionable walks to a nearby delivery moogle and claims waiting Mog Station and reward mail through Mogmail. Older versions saved this as off before it had a setting, so it was turned on."),
            new(() => _L("Claim Mog Station and reward mail"),
                x => x.General.ClaimMail, (x, value) => x.General.ClaimMail = value)),
        new(Rewrite,
            () => _L("Reward items are no longer opened for you"),
            () => _L("Coffers, minions, emotes and other redeemable items now stay in your inventory unless you turn this on."),
            new(() => _L("Automatically open redeemable items (coffers, minions, emotes, etc.)"),
                x => x.Advanced.AutoRedeemRewardItems, (x, value) => x.Advanced.AutoRedeemRewardItems = value)),
        new(Rewrite,
            () => _L("Stop commands and problem stops"),
            () => _L("What Questionable does after it stops (travel, commands and the action after that) can now skip problem stops. Your earlier behaviour was kept."),
            new(() => _L("Do this after a problem stop too (stuck, too many deaths, missing path)"),
                x => x.Stop.RunAfterProblemStop, (x, value) => x.Stop.RunAfterProblemStop = value, Switch: false)),
        new(Added,
            () => _L("Free job gear is collected for you"),
            () => _L("Between quests, Questionable fetches the free level 80, 89 and 99 job gear once its shop is unlocked and it beats what you wear, then equips your best gear."),
            new(() => _L("Collect free job gear"),
                x => x.General.CollectJobGear, (x, value) => x.General.CollectJobGear = value)),
        new(Added,
            () => _L("Gear is repaired for you"),
            () => _L("Between quests, gear below the set condition is repaired with Dark Matter when one of your crafters can, otherwise at a mender for gil."),
            new(() => _L("Repair gear"),
                x => x.General.RepairGear, (x, value) => x.General.RepairGear = value)),
        new(Added,
            () => _L("The Hall of the Novice is run for you"),
            () => _L("Before a main story quest, Questionable runs the Hall of the Novice through AutoDuty for the Neophyte's Ring once its exercises are unlocked."),
            new(() => _L("Run the Hall of the Novice for the Neophyte's Ring"),
                x => x.General.RunNoviceHall, (x, value) => x.General.RunNoviceHall = value)),
        new(Added,
            () => _L("Quests waiting on a duty AutoDuty won't run are set aside"),
            () => _L("When a quest needs a dungeon, trial or raid that AutoDuty won't run, Questionable puts it aside and carries on with other quests until you've run it."),
            new(() => _L("Set aside quests that wait on a duty AutoDuty won't run"),
                x => x.Duties.SetAsideManualDuties, (x, value) => x.Duties.SetAsideManualDuties = value, Switch: false)),
        new(Added,
            () => _L("Failed quest battles are retried"),
            () => _L("When a quest battle run by Boss Mod fails, Questionable starts it again."),
            new(() => _L("Retry a failed quest battle"),
                x => x.SinglePlayerDuties.RetryOnFailure, (x, value) => x.SinglePlayerDuties.RetryOnFailure = value)),
        new(Fork,
            () => _L("Runs keep going overnight"),
            () => _L("When it can't get somewhere, it now tries other ways to travel, does the step again and starts the run again if it still stopped. A quest that keeps failing is skipped for a while. See the Overnight page, and /qst log for what happened."),
            new(() => _L("Carry on after a problem"),
                x => x.Recovery.Enabled, (x, value) => x.Recovery.Enabled = value)),
        new(Fork,
            () => _L("A plan for the whole night"),
            () => _L("The new Plan window (/qst plan) runs several goals in a row: quests, leveling a job in dungeons and FATEs, dailies, deliveries and commands for other plugins. When the story needs a higher level, it levels up first and then goes back to the story."),
            new(() => _L("Level up when quests need a higher level"),
                x => x.Plan.LevelForStory, (x, value) => x.Plan.LevelForStory = value)),
        new(Shopping,
            () => _L("Better gear is bought for you"),
            () => _L("When your gear is far behind your level, Knightshopper now buys better pieces from vendors between quests, for a tenth of your gil per trip at most. When a story duty needs a higher item level, it may spend up to half of your gil."),
            new(() => _L("Buy better gear from vendors"),
                x => x.General.BuyGear, (x, value) => x.General.BuyGear = value)),
        new(Shopping,
            () => _L("Healing potions are bought for you"),
            () => _L("When you have fewer than 3 useful healing potions, 15 new ones are bought between quests."),
            new(() => _L("Buy new potions when they run out"),
                x => x.General.BuyPotions, (x, value) => x.General.BuyPotions = value)),
        new(Tests,
            () => _L("Shorter pauses"),
            () => _L("Questionable measures how fast the game reacts to you and no longer waits longer than that after talking to someone. After a fight or a problem it takes the full pauses for a while."),
            new(() => _L("Shorten pauses when the game answers fast"),
                x => x.Recovery.ShortPauses, (x, value) => x.Recovery.ShortPauses = value)),
        new(Exchanges,
            () => _L("Better gear is bought with tomestones too"),
            () => _L("When your gear is far behind your level and gil buys nothing better, Allagan Tomestones of Poetics are spent on it. When a story duty needs a higher item level, other tomestones and hunt currencies can be spent, too."),
            new(() => _L("Use tomestones and hunt currencies too"),
                x => x.General.BuyGearForTomestones, (x, value) => x.General.BuyGearForTomestones = value)),
    ];

    // No saved version means the user is from before this window.
    internal static IReadOnlyList<Entry> Unseen(IReadOnlyList<Entry> entries, string? seen) =>
        Version.TryParse(seen, out Version? last)
            ? entries.Where(x => x.Version > last).ToList()
            : entries;
}
