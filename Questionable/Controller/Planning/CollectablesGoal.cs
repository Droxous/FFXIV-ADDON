// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using Questionable.Controller.Steps.Shared;
using Entry = Questionable.Data.CollectableShop.Entry;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Makes or gathers collectables and trades them for scrips, until no more scrips fit.
[RegisterSingleton<IGoalRunner, CollectablesGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class CollectablesGoal(
    CollectableShop shop,
    CraftPick craftPick,
    ArtisanIpc artisan,
    GatherChillIpc gatherChill,
    FeeshIpc feesh,
    JobLeveling leveling,
    ClassJobUtils classJobUtils,
    ZoneEntry zoneEntry,
    IQuestGameState gameState,
    IDataManager dataManager) : IGoalRunner
{
    // Each one takes a bag slot.
    private const int Batch = 10;
    private const int LowestLevel = 50;
    private static readonly TimeSpan LookAgain = TimeSpan.FromHours(1);
    private readonly HashSet<uint> _failed = [];

    public EGoal Kind => EGoal.Collectables;

    public void Begin() => _failed.Clear();

    internal static bool Fits(Job job) => job is >= Job.CRP and <= Job.FSH;

    private Job JobOf(PlanGoal goal) => goal.JobId == 0 ? leveling.StartJob ?? JobLeveling.CurrentJob : (Job)goal.JobId;

    public GoalCheck Check(PlanGoal goal)
    {
        Job job = JobOf(goal);
        if (!Fits(job))
            return GoalCheck.Blocked(_L("Pick a crafter or gatherer for collectables."));
        if (job.IsCrafter() && CraftGoal.CheckArtisan(artisan) is { } blocked)
            return blocked;
        if (JobLeveling.IsGatherer(job) && !gatherChill.IsAvailable())
            return GoalCheck.Blocked(_L("Gathering needs the Gather & Chill plugin."));
        if (job == Job.FSH && !feesh.IsAvailable())
            return GoalCheck.Blocked(_L("Fishing needs Feesh, which is part of WahTools."));
        if (JobLeveling.LevelOf(job) < LowestLevel)
            return GoalCheck.Blocked(_LF("{0} needs to be level {1} for collectables.", job, LowestLevel));
        if (job != JobLeveling.CurrentJob && classJobUtils.GetJobGearSets(combatOnly: false).All(x => x.ClassJob != job))
            return GoalCheck.Blocked(_LF("No gearset found for {0}", job));
        if (FindAppraiser() == null)
            return GoalCheck.Blocked(_L("Appraisers trade with you after the quests \"Inscrutable Tastes\" in Mor Dhona or \"Go West, Craftsman\" in Idyllshire, and you need the aetheryte there."));
        if (Inventory.FreeSlots() < Batch + GatherGoal.KeepFree && Ready(goal, job) == null)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));
        if (Fitting(goal, job).FirstOrDefault() is null)
            return shop.For(job, JobLeveling.LevelOf(job), goal.CurrencyId).Any()
                ? GoalCheck.Done(_L("You can't hold more of these scrips. A goal that buys items can spend them."), DateTime.Now + LookAgain)
                : GoalCheck.Blocked(_LF("Appraisers want nothing from {0} at this level for these scrips.", job));
        return Pick(goal, job) != null ? GoalCheck.Ready : GoalCheck.Blocked(_LF("Nothing that {0} can make or gather now is wanted.", job));
    }

    public GoalRound? CreateRound(PlanGoal goal)
    {
        Job job = JobOf(goal);
        if (job != JobLeveling.CurrentJob)
            return JobLeveling.SwitchRound(job);
        if (FindAppraiser() is not { } appraiser || Pick(goal, job) is not { } pick)
            return null;

        int before = CollectableShop.Held(pick);
        int scrips = Inventory.Count(pick.ScripId, EItemQuality.NQ);
        List<ITask> tasks = before == 0 ? [new EquipRecommended.EquipTask(), .. Work(pick)] : [];
        return new(_LF("Collectables: {0}", pick.Name))
        {
            Tasks =
            [
                .. tasks,
                new Travel.Task(appraiser.TerritoryId, appraiser.Position, appraiser.DataId),
                new MountStep.UnmountTask(),
                new CollectableTrade.Task(appraiser.DataId, pick),
            ],
            Proof = GoalRound.Need(() => Inventory.Count(pick.ScripId, EItemQuality.NQ) > scrips, _L("no scrips came in")),
            Count = () => Inventory.Count(pick.ScripId, EItemQuality.NQ) > scrips ? 1 : 0,
            GotSome = () => Inventory.Count(pick.ScripId, EItemQuality.NQ) > scrips,
            Ended = _ =>
            {
                if (Inventory.Count(pick.ScripId, EItemQuality.NQ) <= scrips)
                    _failed.Add(pick.ItemId);
            },
        };
    }

    // The crafted quality decides whether they are good enough, so Artisan's own settings matter.
    private List<ITask> Work(Entry entry) => entry.Job switch
    {
        Job.MIN or Job.BTN => [new Gather.Task(new() { ItemId = entry.ItemId, ItemCount = Batch, Collectability = (ushort)entry.Minimum })],
        Job.FSH => [new Fish.Task(Quest: null, new() { ItemId = entry.ItemId, ItemCount = Batch, Collectability = (ushort)entry.Minimum }, [])],
        _ => CraftOrder.Tasks(entry.Job, entry.ItemId, Inventory.Count(entry.ItemId, collectables: true) + Batch, dataManager.ItemName(entry.ItemId), switchJob: false),
    };

    private Entry? Pick(PlanGoal goal, Job job) =>
        Ready(goal, job) ?? Fitting(goal, job).Where(x => !_failed.Contains(x.ItemId)).Take(12).FirstOrDefault(CanDo);

    // In the bags already.
    private Entry? Ready(PlanGoal goal, Job job) => Fitting(goal, job).FirstOrDefault(x => !_failed.Contains(x.ItemId) && CollectableShop.Held(x) > 0);

    private IEnumerable<Entry> Fitting(PlanGoal goal, Job job) => shop.For(job, JobLeveling.LevelOf(job), goal.CurrencyId)
        .Where(x => Inventory.Count(x.ScripId, EItemQuality.NQ) + x.Reward <= shop.LimitOf(x.ScripId));

    private bool CanDo(Entry entry) => entry.Job switch
    {
        Job.MIN or Job.BTN => gatherChill.CanGather(entry.ItemId),
        Job.FSH => true,
        _ => craftPick.CanMake(entry.Job, entry.ItemId, Batch),
    };

    private CollectableShop.Appraiser? FindAppraiser() =>
        CollectableShop.Appraisers.FirstOrDefault(x => gameState.IsQuestComplete(x.Quest) && zoneEntry.CanEnter(x.TerritoryId));
}
