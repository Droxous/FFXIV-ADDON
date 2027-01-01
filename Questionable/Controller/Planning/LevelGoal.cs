using ECommons.ExcelServices;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, LevelGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class LevelGoal(JobLeveling leveling, JobStart starts, ClassJobUtils classJobUtils) : IGoalRunner
{
    // More than it takes to change to another dungeon or to FATEs.
    internal const int MaxTries = 4;
    private const int MaxReasons = 3;
    private static readonly TimeSpan RestFor = TimeSpan.FromHours(1);

    // Jobs of a group that get nowhere, so that the others go on.
    private readonly Dictionary<Job, (int Fails, DateTime At)> _failed = [];
    // Classes that couldn't become their job.
    private readonly HashSet<Job> _noUpgrade = [];

    public EGoal Kind => EGoal.LevelJob;

    public void Begin()
    {
        _failed.Clear();
        _noUpgrade.Clear();
    }

    public GoalCheck Check(PlanGoal goal)
    {
        if (goal.Jobs == EJobGroup.None)
        {
            Job job = JobOf(goal);
            return (HasSet(job) ? null : CheckStart(JobStart.BaseOf(job), goal.Level)) ?? leveling.Check(job, goal.Level);
        }

        List<Job> jobs = [.. JobsOf(goal.Jobs)];
        return Combine(jobs.Select(x => CheckJob(x, goal.Level)).Concat(MissingOf(goal).Select(x => CheckStart(x, goal.Level)).OfType<GoalCheck>()),
            _LF("{0} are at level {1}", JobGroups.TitleOf(goal.Jobs), goal.Level));
    }

    private List<Job> MissingOf(PlanGoal goal) => goal.Jobs == EJobGroup.None
        ? JobOf(goal) is var job && HasSet(job) ? [] : [JobStart.BaseOf(job)]
        : JobStart.Missing(goal.Jobs, JobsOf(goal.Jobs));

    private bool HasSet(Job job) => job == JobLeveling.CurrentJob || classJobUtils.GetJobGearSets(combatOnly: false).Any(x => x.ClassJob == job);

    // A class that got its job since the goal was made goes on as that job.
    private Job JobOf(PlanGoal goal)
    {
        Job job = leveling.JobFor((Job)goal.JobId);
        return HasSet(job) ? job : classJobUtils.GetJobGearSets(combatOnly: false).Select(x => x.ClassJob).Prepend(JobLeveling.CurrentJob)
            .Where(x => JobStart.BaseOf(x) == JobStart.BaseOf(job)).DefaultIfEmpty(job).First();
    }

    private GoalCheck? CheckStart(Job job, int target)
    {
        GoalCheck? check = starts.Check(job, target);
        return check?.State == GoalCheck.EState.Ready && RestsUntil(job) is { } until
            ? GoalCheck.Blocked(_LF("Getting {0} ready failed, it gets another try later.", job), until)
            : check;
    }

    public bool CannotWait(PlanGoal goal) => OceanBoat.IsDue(DateTime.UtcNow) && (goal.Jobs == EJobGroup.None
        ? JobOf(goal) == Job.FSH && HasSet(Job.FSH)
        : JobsOf(goal.Jobs).Contains(Job.FSH) && CheckJob(Job.FSH, goal.Level).State == GoalCheck.EState.Ready);

    public IEnumerable<uint> NextZones(PlanGoal goal) => goal.Jobs == EJobGroup.None
        ? leveling.NextZones(JobOf(goal))
        : ReadyJobs(goal).Take(1).SelectMany(leveling.NextZones);

    public GoalOutlook Look(PlanGoal goal)
    {
        List<Job> jobs = goal.Jobs == EJobGroup.None ? [JobOf(goal)] : [.. JobsOf(goal.Jobs).Concat(MissingOf(goal)).Distinct()];
        int target = Math.Min(goal.Level, JobLeveling.MaxLevel);
        List<(Job Job, int Levels)> left = [.. jobs.Select(x => (x, Math.Max(0, target - JobLeveling.LevelOf(x)))).Where(x => x.Item2 > 0)];
        return new(_LF("{0} levels for {1}", left.Sum(x => x.Levels), string.Join(", ", left.Select(x => x.Job))))
        {
            Work = [.. left.Select(x => (WorkTimes.LevelOf(x.Job), (double)x.Levels))],
        };
    }

    public GoalRound? CreateRound(PlanGoal goal)
    {
        List<Job> ready = goal.Jobs == EJobGroup.None ? [] : [.. ReadyJobs(goal)];
        // The boat doesn't wait, and a combat job goes on to its level before the next one starts.
        bool goesOn = ready is [var next, ..] && (next == Job.FSH || !CombatController.CantFight(next));
        if (!goesOn && CreateStart(goal) is { } start)
            return start;

        if (goal.Jobs == EJobGroup.None)
            return starts.CreateOwnQuest(JobOf(goal)) ?? CreateUpgrade(JobOf(goal)) ?? leveling.CreateRound(JobOf(goal));

        foreach (Job job in ready)
        {
            if ((starts.CreateOwnQuest(job) ?? CreateUpgrade(job)) is { } own)
                return own;
            if (leveling.CreateRound(job) is { } round)
                return round with
                {
                    Ended = ok =>
                    {
                        round.Ended?.Invoke(ok);
                        Note(job, ok, round.IsStep, DateTime.Now);
                    },
                };

            _failed[job] = (MaxTries, DateTime.Now);
        }

        return null;
    }

    // One job at a time: one that is unlocked already first.
    private GoalRound? CreateStart(PlanGoal goal)
    {
        foreach (Job job in MissingOf(goal).OrderByDescending(x => JobLeveling.LevelOf(x) > 0).ThenBy(CombatController.CantFight))
        {
            if (CheckStart(job, goal.Level)?.State != GoalCheck.EState.Ready)
                continue;
            if (starts.CreateFirstQuest(job) is { } quest)
                return quest;
            if (starts.CreateSet(job) is { } round)
                return round with { Ended = ok => Note(job, ok, isStep: false, DateTime.Now) };
        }

        return null;
    }

    // It levels as the class when that doesn't work.
    private GoalRound? CreateUpgrade(Job job) => _noUpgrade.Contains(job) || starts.CreateUpgrade(job) is not { } round ? null : round with
    {
        Ended = ok =>
        {
            round.Ended?.Invoke(ok);
            if (!ok)
                _noUpgrade.Add(job);
        },
    };

    private IEnumerable<Job> ReadyJobs(PlanGoal goal) => JobGroups.Order(
        JobsOf(goal.Jobs).Where(x => CheckJob(x, goal.Level).State == GoalCheck.EState.Ready).Select(x => (x, JobLeveling.LevelOf(x))), JobLeveling.CurrentJob);

    private GoalCheck CheckJob(Job job, int target)
    {
        GoalCheck check = leveling.Check(job, target);
        return check.State == GoalCheck.EState.Ready && RestsUntil(job) is { } until
            ? GoalCheck.Blocked(_LF("Leveling {0} failed, it gets another try later.", job), until)
            : check;
    }

    // One job that can go on is enough. A time to wait for is better than a reason why nothing works.
    internal static GoalCheck Combine(IEnumerable<GoalCheck> checks, string done)
    {
        List<GoalCheck> all = [];
        foreach (GoalCheck check in checks)
        {
            if (check.State == GoalCheck.EState.Ready)
                return check;
            if (check.State == GoalCheck.EState.Blocked)
                all.Add(check);
        }

        if (all.Count == 0)
            return GoalCheck.Done(done);

        GoalCheck first = all.OrderByDescending(x => x.IsWait).ThenBy(x => x.Until ?? DateTime.MaxValue).First();
        // Each job can have a reason of its own. Another one may go on before the boat leaves.
        return first.Until != null
            ? first with { Until = all.Min(x => x.Until) }
            : first with { Note = string.Join(" ", all.Select(x => x.Note).Distinct().Take(MaxReasons)), IsShort = all.Any(x => x.IsShort) };
    }

    // Changing to the job proves nothing about leveling it.
    internal void Note(Job job, bool ok, bool isStep, DateTime now)
    {
        if (!ok)
        {
            (int fails, DateTime at) = _failed.GetValueOrDefault(job);
            // After its rest it gets all of its tries again.
            _failed[job] = (fails >= MaxTries && at + RestFor <= now ? 1 : fails + 1, now);
        }
        else if (!isStep)
            _failed.Remove(job);
    }

    internal DateTime? RestsUntil(Job job, DateTime? at = null) =>
        _failed.TryGetValue(job, out var failed) && failed.Fails >= MaxTries && failed.At + RestFor is var until && until > (at ?? DateTime.Now) ? until : null;

    // A class and its job share their level.
    private IEnumerable<Job> JobsOf(EJobGroup group) => classJobUtils.GetJobGearSets(combatOnly: false).Select(x => x.ClassJob)
        .Append(JobLeveling.CurrentJob).Where(x => JobGroups.Includes(group, x))
        .OrderByDescending(x => x == JobLeveling.CurrentJob).ThenBy(x => x.IsClass()).DistinctBy(x => x.GetData().ExpArrayIndex);
}
