// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using Questionable.Controller.Steps.Shared;
using Mission = Questionable.Functions.SupplyList.Mission;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Makes or gathers what the Grand Company asks each crafter and gatherer for today, and hands it in.
[RegisterSingleton<IGoalRunner, SupplyGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class SupplyGoal(
    SupplyList supplies,
    CraftPick craftPick,
    ArtisanIpc artisan,
    GatherChillIpc gatherChill,
    FeeshIpc feesh,
    ClassJobUtils classJobUtils,
    IDataManager dataManager) : IGoalRunner
{
    private const int MaxTries = 2;
    private readonly Dictionary<Job, int> _fails = [];

    public EGoal Kind => EGoal.Supply;

    public void Begin() => _fails.Clear();

    public GoalCheck Check(PlanGoal goal)
    {
        if (CompanyRanks.OwnOfficer == null)
            return GoalCheck.Blocked(_L("Join a Grand Company first."));
        if (Inventory.FreeSlots() < GatherGoal.KeepFree)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));
        if (supplies.Today == null || Open().Any())
            return GoalCheck.Ready;

        List<Job> left = [.. supplies.Today.Where(x => x.IsOpen).Select(x => x.Job)];
        return GoalCheck.Done(left.Count == 0
            ? _L("All missions handed in for today")
            : _LF("Can't be done today: {0}", string.Join(", ", left)), GameResets.SupplyLocal);
    }

    public IEnumerable<uint> NextZones(PlanGoal goal) => CompanyRanks.OwnOfficer is { } officer ? [officer.TerritoryId] : [];

    public GoalRound? CreateRound(PlanGoal goal)
    {
        if (CompanyRanks.OwnOfficer is not { } officer)
            return null;

        ITask[] visit = [new Travel.Task(officer.TerritoryId, officer.Position, officer.DataId), new MountStep.UnmountTask()];
        if (supplies.Today == null)
            return new(_L("Asking for today's missions")) { Tasks = [.. visit, new SupplyStep.Task(officer.DataId)] };

        List<Mission> open = [.. Open()];
        if (open.Find(x => !HasAll(x)) is { } next)
            return new(_LF("{0}x {1} for the Grand Company", next.Count, dataManager.ItemName(next.ItemId)))
            {
                Tasks = [.. SwitchTo(next.Job), new EquipRecommended.EquipTask(), Work(next)],
                Proof = GoalRound.Need(() => HasAll(next), _L("there still aren't enough of them")),
                Ended = ok => Remember(next.Job, ok),
            };

        return open.Count == 0 ? null : new(_L("Handing in supplies"))
        {
            // Each is handed in by its own job.
            Tasks = [.. visit, .. open.SelectMany(x => SwitchTo(x.Job).Append(new SupplyStep.Task(officer.DataId, x.Job)))],
            Count = () => open.Count(x => !IsOpen(x.Job)),
            GotSome = () => open.Any(x => !IsOpen(x.Job)),
            Ended = _ =>
            {
                // One after the other, so the first that is left is the one that failed.
                if (open.Find(x => IsOpen(x.Job)) is { } failed)
                    Remember(failed.Job, ok: false);
            },
        };
    }

    private bool IsOpen(Job job) => supplies.Today?.Any(x => x.Job == job && x.IsOpen) == true;

    private static bool HasAll(Mission mission) => Inventory.Count(mission.ItemId) >= mission.Count;

    private static IEnumerable<ITask> SwitchTo(Job job) => [new SwitchClassJob.Task(job), new WaitAtEnd.WaitDelay()];

    // A crafter's step can be several tasks, but the switch is done already.
    private ITask Work(Mission mission) => mission.Job switch
    {
        Job.MIN or Job.BTN => new Gather.Task(new() { ItemId = mission.ItemId, ItemCount = mission.Count }),
        Job.FSH => new Fish.Task(Quest: null, new() { ItemId = mission.ItemId, ItemCount = mission.Count }, []),
        _ => CraftOrder.Tasks(mission.Job, mission.ItemId, mission.Count, dataManager.ItemName(mission.ItemId), switchJob: false)[^1],
    };

    private void Remember(Job job, bool ok)
    {
        if (ok)
            _fails.Remove(job);
        else
            _fails[job] = _fails.GetValueOrDefault(job) + 1;
    }

    private IEnumerable<Mission> Open()
    {
        HashSet<Job> geared = [.. classJobUtils.GetJobGearSets(combatOnly: false).Select(x => x.ClassJob)];
        HashSet<uint> worn = ArmouryRoom.GearsetItems();
        return (supplies.Today ?? []).Where(x => x.IsOpen && x.Count > 0 && geared.Contains(x.Job) && _fails.GetValueOrDefault(x.Job) < MaxTries &&
                                                 !worn.Contains(x.ItemId) && (HasAll(x) || CanDo(x)));
    }

    private bool CanDo(Mission mission) => mission.Job switch
    {
        Job.MIN or Job.BTN => gatherChill.IsAvailable() && gatherChill.CanGather(mission.ItemId),
        Job.FSH => feesh.IsAvailable(),
        _ => artisan.IsLoaded() && craftPick.CanMake(mission.Job, mission.ItemId, mission.Count),
    };
}
