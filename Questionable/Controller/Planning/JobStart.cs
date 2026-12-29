// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game;
using Lumina.Excel.Sheets;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Planning;

// Gets jobs ready that have no gearset yet: unlocks them, puts their weapon on and saves the set.
[RegisterSingleton]
internal sealed class JobStart(
    JobLeveling leveling,
    SideQuestGoal quests,
    QuestFunctions questFunctions,
    QuestRegistry questRegistry,
    IDataManager dataManager,
    Configuration configuration)
{
    // From here on a class has its job.
    private const int JobLevel = 30;

    // The first quest done as this class or job. Its route puts the weapon on and saves the gearset.
    private static readonly Dictionary<Job, ushort> FirstQuests = new()
    {
        [Job.GLA] = 286, [Job.PGL] = 553, [Job.MRD] = 312, [Job.LNC] = 218, [Job.ARC] = 219, [Job.CNJ] = 211,
        [Job.THM] = 346, [Job.ACN] = 454, [Job.ROG] = 104,
        [Job.CRP] = 205, [Job.BSM] = 292, [Job.ARM] = 274, [Job.GSM] = 610, [Job.LTW] = 209, [Job.WVR] = 535,
        [Job.ALC] = 577, [Job.CUL] = 254, [Job.MIN] = 599, [Job.BTN] = 208, [Job.FSH] = 1108,
        [Job.MCH] = 1697, [Job.DRK] = 2054, [Job.AST] = 2013, [Job.SAM] = 2560, [Job.RDM] = 2577, [Job.GNB] = 3262,
        [Job.DNC] = 3250, [Job.RPR] = 4074, [Job.SGE] = 4068, [Job.VPR] = 4849, [Job.PCT] = 4855,
    };

    // The quest that gives the job's crystal.
    private static readonly Dictionary<Job, ushort> JobQuests = new()
    {
        [Job.PLD] = 1055, [Job.MNK] = 1061, [Job.WAR] = 1049, [Job.DRG] = 1067, [Job.BRD] = 1085, [Job.WHM] = 1079,
        [Job.BLM] = 1073, [Job.SMN] = 1091, [Job.SCH] = 1097, [Job.NIN] = 212,
    };

    public static IEnumerable<Job> All => FirstQuests.Keys;

    // A class and its job share their level, so one of them is enough.
    public static Job BaseOf(Job job) => ClassJobUtils.ClassOf(job) is not Job.ADV and var classJob ? classJob : job;

    internal static List<Job> Missing(EJobGroup group, IEnumerable<Job> have)
    {
        HashSet<Job> bases = [.. have.Select(BaseOf)];
        return [.. JobGroups.Of(group).Select(BaseOf).Distinct().Where(x => FirstQuests.ContainsKey(x) && !bases.Contains(x))];
    }

    // Null: nothing to do, or it's out of reach for this account.
    public GoalCheck? Check(Job job, int target)
    {
        if (!FirstQuests.TryGetValue(job, out ushort first) || StartLevelOf(job) >= target || JobLeveling.LevelOf(job) >= target)
            return null;

        QuestId quest = new(first);
        bool unlocked = JobLeveling.LevelOf(job) > 0;
        if (!unlocked && questFunctions.IsQuestUnobtainable(quest))
            return null;
        if (leveling.Lacks(job) is { } lacks)
            return lacks;
        if (quests.HasWork([quest]) || unlocked && FindWeapon(job) != null)
            return GoalCheck.Ready;
        return quests.RetryAt([quest]) is { } retry
            ? GoalCheck.Blocked(_L("Some quests failed and get another try later."), retry)
            : GoalCheck.Blocked(unlocked
                ? _LF("There is no weapon or tool for {0} in your bags.", job)
                : _LF("{0} can't be unlocked yet. It needs the main story, a higher level or an aetheryte first.", job));
    }

    // Brings the weapon and experience.
    public GoalRound? CreateFirstQuest(Job job) => CreateQuest([new QuestId(FirstQuests[job])]);

    // The quests of the job itself give its skills and gear. Fishing needs more than a quest route for them.
    public GoalRound? CreateOwnQuest(Job job) => job == Job.FSH
        ? null
        : CreateQuest([.. questRegistry.GetKnownClassJobQuests(job, includeRoleQuests: false).Select(x => x.QuestId)]);

    // One that fails gets another try later and doesn't hold up the leveling.
    private GoalRound? CreateQuest(List<ElementId> wanted) => quests.RoundFor(wanted) is { } round ? round with { IsTrial = true } : null;

    public GoalRound? CreateSet(Job job) => JobLeveling.LevelOf(job) == 0 || FindWeapon(job) is not { } weapon
        ? null
        : new(_LF("Making a gearset for {0}", job))
        {
            Tasks =
            [
                new EquipItem.Task(weapon), new WaitAtEnd.WaitDelay(), new CreateGearset.Task(), new EquipRecommended.EquipTask(),
                new UpdateGearset.Task(job), new WaitAtEnd.WaitDelay(),
            ],
            IsStep = true,
            Proof = GoalRound.Need(() => JobLeveling.CurrentJob == job, _L("the job didn't change")),
        };

    // From level 30 a class is far weaker than its job.
    public GoalRound? CreateUpgrade(Job job)
    {
        Job wanted = ClassJobUtils.FollowUpJob(job, configuration.General.ArcanistJob);
        if (wanted == job || JobLeveling.LevelOf(job) < JobLevel || !JobQuests.TryGetValue(wanted, out ushort quest))
            return null;

        return ClassJobUtils.ClassToJobStone(job) is (Job next, ushort crystal)
            ? new(_LF("{0} becomes {1}", job, next))
            {
                Tasks =
                [
                    new SwitchClassJob.Task(job), new EquipItem.Task(crystal), new WaitAtEnd.WaitDelay(), new CreateGearset.Task(),
                    new EquipRecommended.EquipTask(), new WaitAtEnd.WaitDelay(),
                ],
                IsStep = true,
                Proof = GoalRound.Need(() => JobLeveling.CurrentJob == next, _L("the job didn't change")),
            }
            : CreateQuest([new QuestId(quest)]);
    }

    private int StartLevelOf(Job job) => dataManager.GetExcelSheet<ClassJob>().GetRowOrDefault((uint)job)?.StartingLevel ?? 1;

    private unsafe uint? FindWeapon(Job job)
    {
        InventoryManager* inventory = InventoryManager.Instance();
        if (inventory == null)
            return null;

        int level = JobLeveling.LevelOf(job);
        // Something in the bags may be for sale, and wearing it would bind it.
        (uint Id, bool FromChest, uint Level)? best = null;
        foreach (InventoryType bag in (InventoryType[])[InventoryType.ArmoryMainHand, InventoryType.Inventory1, InventoryType.Inventory2, InventoryType.Inventory3, InventoryType.Inventory4])
        {
            InventoryContainer* container = inventory->GetInventoryContainer(bag);
            for (int i = 0; container != null && i < container->Size; ++i)
            {
                InventoryItem* piece = container->GetInventorySlot(i);
                if (piece != null && piece->ItemId != 0 && dataManager.GetExcelSheet<Item>().GetRowOrDefault(piece->ItemId) is { } item &&
                    IsWeapon(item) && item.LevelEquip <= level && item.ClassJobCategory.Value.IsJobInCategory(job) &&
                    (best == null || !best.Value.FromChest && bag == InventoryType.ArmoryMainHand ||
                     best.Value.FromChest == (bag == InventoryType.ArmoryMainHand) && item.LevelItem.RowId > best.Value.Level))
                    best = (item.RowId, bag == InventoryType.ArmoryMainHand, item.LevelItem.RowId);
            }
        }

        return best?.Id;
    }

    // One that every class can hold wouldn't change the class.
    private static bool IsWeapon(Item item) => item.EquipSlotCategory.ValueNullable?.MainHand == 1 && item.ClassJobCategory.RowId > 1;
}
