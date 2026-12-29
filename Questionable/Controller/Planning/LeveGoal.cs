// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Movement;
using Questionable.Controller.Steps.Shared;
using Leve = Questionable.Data.LeveBook.Leve;
using Levemete = Questionable.Data.LeveBook.Levemete;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Takes levequests for a job, does them and hands them in, until the allowances run out.
[RegisterSingleton<IGoalRunner, LeveGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class LeveGoal(
    LeveBook book,
    JobLeveling jobLeveling,
    ClassJobUtils classJobUtils,
    CraftPick craftPick,
    ArtisanIpc artisan,
    FeeshIpc feesh,
    ZoneEntry zoneEntry,
    QuestFunctions questFunctions,
    IClientState clientState,
    IDataManager dataManager,
    ILogger<LeveGoal> logger) : IGoalRunner
{
    private const int PerTrip = 3;
    private const int MaxTries = 2;
    private const int MaxLooks = 40;
    private const int MaxFighterLevel = 60;
    private const float TalkRange = 3;
    private static readonly TimeSpan LookAgain = TimeSpan.FromHours(1);

    // City districts without an aetheryte, and the one next to them.
    private static readonly Dictionary<uint, uint> Gates = new() { [128] = 129, [131] = 130, [133] = 132, [419] = 418 };

    private readonly Dictionary<uint, int> _fails = [];
    private readonly Dictionary<(uint Levemete, Job Job), DateTime> _nothingAt = [];
    private readonly Dictionary<PlanGoal, int> _handedIn = [];

    public EGoal Kind => EGoal.Leves;

    internal static bool HasLeves(Job job) => job != Job.ADV;

    public void Begin()
    {
        _fails.Clear();
        _nothingAt.Clear();
        _handedIn.Clear();
    }

    // No more than the goal still needs. A repeating plan counts from the start again.
    internal static int TripSize(int wanted, int done) => wanted > 0 ? Math.Min(wanted - done % wanted, PerTrip) : PerTrip;

    private Job JobOf(PlanGoal goal) => goal.JobId == 0 ? jobLeveling.StartJob ?? JobLeveling.CurrentJob : (Job)goal.JobId;

    public GoalCheck Check(PlanGoal goal)
    {
        Job job = JobOf(goal);
        if (!HasLeves(job))
            return GoalCheck.Blocked(_L("Pick a job for levequests."));
        if (job.IsCrafter() && CraftGoal.CheckArtisan(artisan) is { } blocked)
            return blocked;
        if (job == Job.FSH && !feesh.IsAvailable())
            return GoalCheck.Blocked(_L("Fishing needs Feesh, which is part of WahTools."));
        if (Inventory.FreeSlots() < GatherGoal.KeepFree)
            return GoalCheck.Blocked(_L("Your inventory is nearly full."));

        int level = JobLeveling.LevelOf(job);
        if (level == 0)
            return GoalCheck.Blocked(_LF("{0} isn't unlocked yet.", job));
        if (!CombatController.CantFight(job) && level > MaxFighterLevel)
            return GoalCheck.Blocked(_LF("Levequests for fighters end at level 58, so {0} gets next to nothing from them.", job));
        if (job != JobLeveling.CurrentJob && classJobUtils.GetJobGearSets(combatOnly: false).All(x => x.ClassJob != job))
            return GoalCheck.Blocked(_LF("No gearset found for {0}", job));
        if (Open(job, level).Any())
            return GoalCheck.Ready;
        if (LeveFunctions.Allowances == 0)
            return GoalCheck.Done(_L("No leve allowances left"), LeveFunctions.NextAllowances.AddMinutes(5));
        if (LeveFunctions.Accepted.Count >= LeveFunctions.MaxAccepted)
            return GoalCheck.Blocked(_L("Your journal is full of other levequests."));
        return Offers(job, level).Any()
            ? GoalCheck.Ready
            : GoalCheck.Blocked(_LF("No levemete you can get to has levequests for {0} that work. Each one asks for a short quest first, like \"Leves of Bentbranch\" in Gridania.", job));
    }

    // Without one in the journal, most likely the best levemete. What is offered there is only looked at when it goes there.
    public IEnumerable<uint> NextZones(PlanGoal goal)
    {
        Job job = JobOf(goal);
        int level = JobLeveling.LevelOf(job);
        List<Leve> open = [.. Open(job, level)];
        return open.Count > 0 ? Zones(open, WorkZone, CanReach) : Offers(job, level).Take(1).Select(x => x.Levemete.TerritoryId);
    }

    private uint? WorkZone(Leve leve) => LeveFunctions.IsDone(leve.Id) ? null
        : leve.Fight?.TerritoryId ?? (JobLeveling.IsGatherer(leve.Job) ? book.RouteOf(leve.Id)?.TerritoryId : null);

    // Those for one client are done together, and handed in at the end.
    internal static IEnumerable<uint> Zones(IReadOnlyList<Leve> open, Func<Leve, uint?> workZone, Func<uint, bool> canReach) =>
        open.Where(x => x.Client.DataId == open[0].Client.DataId).Select(workZone).OfType<uint>()
            .Append(open[0].Client.TerritoryId).Where(canReach).Distinct();

    public GoalRound? CreateRound(PlanGoal goal)
    {
        Job job = JobOf(goal);
        if (job != JobLeveling.CurrentJob)
            return JobLeveling.SwitchRound(job);

        int level = JobLeveling.LevelOf(job);
        List<Leve> open = [.. Open(job, level)];
        if (open.Count > 0)
            return CreateWork(goal, job, [.. open.Where(x => x.Client.DataId == open[0].Client.DataId)]);

        HashSet<uint> worn = ArmouryRoom.GearsetItems();
        foreach ((Levemete levemete, List<Leve> offered) in Offers(job, level))
        {
            List<Leve> wanted = [.. offered.Take(MaxLooks).Where(x => CanDo(x, worn))];
            if (wanted.Count == 0)
            {
                _nothingAt[(levemete.DataId, job)] = DateTime.Now;
                continue;
            }

            int before = LeveFunctions.Accepted.Count;
            int count = Math.Min(TripSize(goal.Count, _handedIn.GetValueOrDefault(goal)), LeveFunctions.Allowances);
            return new(_LF("Taking levequests for {0}", job))
            {
                Tasks =
                [
                    new Travel.Task(levemete.TerritoryId, levemete.Position, levemete.DataId),
                    new LeveTake.Task(levemete.DataId, job, wanted[0].Level, [.. wanted.Select(x => x.Id)], count),
                ],
                Ended = _ =>
                {
                    if (LeveFunctions.Accepted.Count <= before)
                        _nothingAt[(levemete.DataId, job)] = DateTime.Now;
                },
            };
        }

        return null;
    }

    // In the journal, for the job, and not given up on.
    private IEnumerable<Leve> Open(Job job, int level) => LeveFunctions.Accepted.Select(book.Find).OfType<Leve>()
        .Where(x => x.IsFor(job) && x.Level <= level && !x.IsTooWeakFor(level) && _fails.GetValueOrDefault(x.Id) < MaxTries && CanReach(x.Client.TerritoryId));

    // Where to take leves, best level first, with what could be offered there.
    private IEnumerable<(Levemete Levemete, List<Leve> Leves)> Offers(Job job, int level) => book.Levemetes
        .Where(x => DateTime.Now - _nothingAt.GetValueOrDefault((x.DataId, job)) > LookAgain && CanReach(x.TerritoryId) &&
                    questFunctions.IsQuestComplete(new QuestId(x.QuestId)))
        .Select(x => (x, Sort(x.Leves.Select(book.Find).OfType<Leve>()
            .Where(y => y.IsFor(job) && y.Level <= level && !y.IsTooWeakFor(level) && _fails.GetValueOrDefault(y.Id) < MaxTries && !LeveFunctions.IsAccepted(y.Id)),
            y => y.ItemId != 0 && Inventory.Count(y.ItemId) >= y.Amount)))
        .Where(x => x.Item2.Count > 0)
        .OrderByDescending(x => x.Item2.Max(y => y.Level)).ThenByDescending(x => x.x.TerritoryId == clientState.TerritoryType);

    // The highest level gives the most, then what goes wrong least, then what's in the bags already, then the ones that can be handed in several times.
    internal static List<Leve> Sort(IEnumerable<Leve> leves, Func<Leve, bool> isInBags) =>
        [.. leves.OrderByDescending(x => x.Level).ThenBy(x => x.IsDelicate).ThenByDescending(isInBags).ThenByDescending(x => x.Exp * x.HandIns).ThenBy(x => x.Id)];

    private bool CanReach(uint territoryId) =>
        territoryId == clientState.TerritoryType || zoneEntry.CanEnter(Gates.GetValueOrDefault(territoryId, territoryId));

    private bool CanDo(Leve leve, HashSet<uint> worn) => leve.Job switch
    {
        Job.ADV => leve.Fight is { } fight && CanReach(fight.TerritoryId),
        Job.MIN or Job.BTN => book.RouteOf(leve.Id) is { } route && CanReach(route.TerritoryId),
        Job.FSH => true,
        // Clients would take the gear off someone's gearset.
        _ => !worn.Contains(leve.ItemId) &&
             (Inventory.Count(leve.ItemId) >= leve.Amount || craftPick.CanMake(leve.Job, leve.ItemId, leve.Amount * leve.HandIns)),
    };

    private GoalRound CreateWork(PlanGoal goal, Job job, List<Leve> leves)
    {
        List<ITask> tasks = [];
        if (!CombatController.CantFight(job))
        {
            List<Leve> toDo = [.. leves.Where(x => !LeveFunctions.IsDone(x.Id))];
            foreach (Leve leve in toDo)
                if (leve.Fight is { } fight)
                    tasks.AddRange([new Travel.Task(fight.TerritoryId, fight.Start, null, TalkRange), new LeveFight.Task(leve, Return: leve == toDo[^1])]);
        }
        else if (JobLeveling.IsGatherer(job))
        {
            foreach (Leve leve in leves.Where(x => !LeveFunctions.IsDone(x.Id)))
                if (book.RouteOf(leve.Id) is { } route)
                    tasks.AddRange([new Travel.Task(route.TerritoryId, route.Spots[0].Position, null, TalkRange), new LeveGather.Task(leve, route)]);
        }
        else
        {
            foreach ((uint itemId, int until) in Needs(leves, x => _fails.GetValueOrDefault(x.Id) > 0))
                if (Inventory.Count(itemId) < until)
                    tasks.AddRange(job == Job.FSH
                        ? [new Fish.Task(Quest: null, new() { ItemId = itemId, ItemCount = until }, [])]
                        : CraftOrder.Tasks(job, itemId, until, dataManager.ItemName(itemId), switchJob: false));
        }

        LeveBook.Client client = leves[0].Client;
        tasks.AddRange([new Travel.Task(client.TerritoryId, client.Position, client.DataId), new LeveHandIn.Task(leves)]);
        return new(leves.Count == 1 ? _LF("Levequest: {0}", leves[0].Name) : _LF("{0} levequests, first {1}", leves.Count, leves[0].Name))
        {
            Tasks = [new EquipRecommended.EquipTask(), .. tasks],
            Proof = GoalRound.Need(() => leves.Any(x => !LeveFunctions.IsAccepted(x.Id)), _L("no levequest was handed in")),
            GotSome = () => leves.Any(x => !LeveFunctions.IsAccepted(x.Id)),
            Count = () => leves.Count(x => !LeveFunctions.IsAccepted(x.Id)),
            Ended = _ =>
            {
                _handedIn[goal] = _handedIn.GetValueOrDefault(goal) + leves.Count(x => !LeveFunctions.IsAccepted(x.Id));
                Remember(leves);
            },
        };
    }

    // How many of each item to have. Once only for the ones that failed before.
    internal static Dictionary<uint, int> Needs(IEnumerable<Leve> leves, Func<Leve, bool> onlyOnce) =>
        leves.GroupBy(x => x.ItemId).ToDictionary(x => x.Key, x => x.Sum(y => y.Amount * (onlyOnce(y) ? 1 : y.HandIns)));

    // They are done one after the other, so the first that is left is the one that failed.
    private void Remember(List<Leve> leves)
    {
        List<Leve> left = [.. leves.Where(x => LeveFunctions.IsAccepted(x.Id))];
        if (left.Count == 0)
            return;

        Leve failed = left.FirstOrDefault(x => !LeveHandIn.IsReady(x)) ?? left[0];
        int fails = _fails[failed.Id] = _fails.GetValueOrDefault(failed.Id) + 1;
        logger.LogWarning("The leve '{Leve}' failed {Fails} times", failed.Name, fails);
    }
}
