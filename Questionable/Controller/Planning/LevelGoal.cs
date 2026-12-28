// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

[RegisterSingleton<IGoalRunner, LevelGoal>(Duplicate = DuplicateStrategy.Append)]
internal sealed class LevelGoal(JobLeveling leveling, ClassJobUtils classJobUtils) : IGoalRunner
{
    private const int MaxTries = 2;
    private static readonly TimeSpan RestFor = TimeSpan.FromHours(1);

    // Jobs of a group that get nowhere, so that the others go on.
    private readonly Dictionary<Job, (int Fails, DateTime At)> _failed = [];

    public EGoal Kind => EGoal.LevelJob;

    public void Begin() => _failed.Clear();

    public GoalCheck Check(PlanGoal goal)
    {
        if (goal.Jobs == EJobGroup.None)
            return leveling.Check((Job)goal.JobId, goal.Level);

        List<Job> jobs = [.. JobsOf(goal.Jobs)];
        return jobs.Count == 0
            ? GoalCheck.Blocked(_LF("No gearset found for {0}", JobGroups.NameOf(goal.Jobs)))
            : Combine(jobs.Select(x => CheckJob(x, goal.Level)), _LF("{0}: level {1}. Jobs without a gearset are left out.", JobGroups.TitleOf(goal.Jobs), goal.Level));
    }

    public bool CannotWait(PlanGoal goal) => OceanBoat.IsDue(DateTime.UtcNow) && (goal.Jobs == EJobGroup.None
        ? leveling.JobFor((Job)goal.JobId) == Job.FSH
        : JobsOf(goal.Jobs).Contains(Job.FSH) && CheckJob(Job.FSH, goal.Level).State == GoalCheck.EState.Ready);

    public IEnumerable<uint> NextZones(PlanGoal goal) => goal.Jobs == EJobGroup.None
        ? leveling.NextZones((Job)goal.JobId)
        : ReadyJobs(goal).Take(1).SelectMany(leveling.NextZones);

    public GoalRound? CreateRound(PlanGoal goal)
    {
        if (goal.Jobs == EJobGroup.None)
            return leveling.CreateRound((Job)goal.JobId);

        foreach (Job job in ReadyJobs(goal).ToList())
        {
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

        return all.Count == 0 ? GoalCheck.Done(done) : all.OrderByDescending(x => x.IsWait).ThenBy(x => x.Until ?? DateTime.MaxValue).First();
    }

    // Changing to the job proves nothing about leveling it.
    internal void Note(Job job, bool ok, bool isStep, DateTime now)
    {
        if (!ok)
            _failed[job] = (_failed.GetValueOrDefault(job).Fails + 1, now);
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
