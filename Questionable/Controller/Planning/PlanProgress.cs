using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Which goal is next, and which ones are finished or on hold.
internal sealed class PlanProgress(IEnumerable<PlanGoal> goals)
{
    internal const int MaxFailures = 3;
    // A quest or a job of a group that failed waits on its own, so the next ones get their turn.
    internal const int MaxListFailures = 8;
    internal const int MaxBlocks = 3;
    private static readonly TimeSpan[] Holds = [TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(45), TimeSpan.FromHours(2)];

    internal sealed class Entry(PlanGoal goal)
    {
        public PlanGoal Goal { get; } = goal;
        public int Count { get; set; }
        public TimeSpan Worked { get; set; }
        public int Failures { get; set; }
        public int Holds { get; set; }
        // How often in a row it couldn't even start.
        public int Blocks { get; set; }
        public DateTime? NotBefore { get; set; }
        // Done for now, such as dailies until tomorrow.
        public bool IsDoneForNow { get; set; }
        public bool Finished { get; set; }
        public string? Note { get; set; }

        public bool IsLimitReached =>
            Goal.Count > 0 && Count >= Goal.Count ||
            Goal.Minutes > 0 && Goal.Kind != EGoal.Command && Worked >= TimeSpan.FromMinutes(Goal.Minutes);
    }

    public IReadOnlyList<Entry> Entries { get; } = [.. goals.Where(x => x.Enabled).Select(x => new Entry(x))];

    // Set while nothing but failures happen.
    public DateTime? FailingSince { get; private set; }

    // Something that is done for now goes on at a set time, so one goal that fails doesn't end a plan that starts over.
    public bool ComesBack => Entries.Any(x => x is { Finished: false, IsDoneForNow: true, NotBefore: not null });

    public bool AllFinished => Entries.All(x => x.Finished);

    // What is left can't be done and waiting didn't change that.
    public bool IsStuck => Entries.Any(x => !x.Finished) && Entries.All(x => x.Finished || x.Blocks >= MaxBlocks);

    // Goals that come back tomorrow or can't be done don't keep the others from starting over.
    public bool CanRestart => Entries.Any(x => x.Finished) && Entries.All(x => x.Finished || x.IsDoneForNow || x.Blocks >= MaxBlocks);

    // Only a plan that repeats does finished goals again.
    public bool StartsOver(bool loops) => loops && CanRestart;

    public DateTime? NextTry => Entries.Where(x => !x.Finished).Min(x => x.NotBefore);

    // The list is in order of importance, so an earlier goal that was on hold goes first again.
    public Entry? Next(DateTime now) => Due(now).FirstOrDefault();

    public IEnumerable<Entry> Due(DateTime now) => Entries.Where(x => !x.Finished && (x.NotBefore == null || x.NotBefore <= now));

    // The one that goes on first.
    public Entry? FirstBack => Entries.Where(x => x is { Finished: false, NotBefore: not null }).MinBy(x => x.NotBefore);

    // Only one that can start now or soon is worth leaving this one for.
    public bool HasOther(Entry entry, DateTime now, Func<PlanGoal, bool> isReady) =>
        Entries.Any(x => x != entry && !x.Finished && !x.IsLimitReached && (x.NotBefore == null || x.NotBefore <= now) && isReady(x.Goal));

    // The running goal, then the ones that could go on now.
    public IEnumerable<Entry> ComingUp(Entry? running, DateTime now) =>
        Entries.Where(x => x == running).Concat(Entries.Where(x => x != running && !x.IsLimitReached && (x.NotBefore == null || x.NotBefore <= now)))
            .Where(x => !x.Finished);

    // One goal after the other, so that the later ones aren't looked at once there are enough zones.
    internal static IEnumerable<uint> Zones(IEnumerable<Entry> entries, Func<PlanGoal, IReadOnlyList<uint>> nextZones, Func<PlanGoal, bool> isReady) =>
        entries.SelectMany(x => nextZones(x.Goal) is { Count: > 0 } zones && isReady(x.Goal) ? zones : []);

    // Nothing can be done right now, and nothing is sure to come back.
    public void NoteIdle(DateTime now)
    {
        if (!Entries.Any(x => x is { Finished: false, IsDoneForNow: true } && x.NotBefore > now))
            FailingSince ??= now;
    }

    // Something worked, even when it brought the goal no further.
    public void NoteWork() => FailingSince = null;

    // Proven false: it ran, but nothing shows that the goal works, so earlier failures still count.
    public void Succeeded(Entry entry, int count, bool proven = true)
    {
        entry.Blocks = 0;
        entry.Count += count;
        if (!proven)
            return;

        entry.Failures = 0;
        entry.Holds = 0;
        entry.NotBefore = null;
        entry.Note = null;
        FailingSince = null;
    }

    // True once the goal is put on hold.
    public bool Failed(Entry entry, DateTime now, string reason, bool holdNow = false)
    {
        FailingSince ??= now;
        entry.Note = reason;
        if (++entry.Failures < (entry.Goal.Kind == EGoal.SideQuests || entry.Goal.Jobs != EJobGroup.None ? MaxListFailures : MaxFailures) && !holdNow)
            return false;

        entry.Failures = 0;
        Hold(entry, now + Holds[Math.Min(entry.Holds, Holds.Length - 1)], reason);
        entry.Holds++;
        return true;
    }

    public static void Hold(Entry entry, DateTime until, string? note)
    {
        entry.NotBefore = until;
        entry.Note = note;
    }

    public static void Block(Entry entry, DateTime until, string? note)
    {
        entry.Blocks++;
        Hold(entry, until, note);
    }

    // It comes at a set time, which keeps no other goal from starting over.
    public static void Wait(Entry entry, DateTime until, string? note)
    {
        entry.Blocks = 0;
        entry.IsDoneForNow = true;
        Hold(entry, until, note);
    }

    // The more important goals whose turn it is.
    public IEnumerable<Entry> DueBefore(Entry entry, DateTime now) =>
        Entries.TakeWhile(x => x != entry).Where(x => !x.Finished && !x.IsLimitReached && (x.NotBefore == null || x.NotBefore <= now));

    public static void FinishUntil(Entry entry, DateTime until, string? note)
    {
        Reset(entry);
        Hold(entry, until, note);
        entry.IsDoneForNow = true;
    }

    public static void Finish(Entry entry, string? note)
    {
        entry.Finished = true;
        entry.NotBefore = null;
        entry.Note = note;
    }

    // What one goal brought, such as levels or an unlocked job, may be what others were missing.
    public void Unblock()
    {
        foreach (Entry entry in Entries.Where(x => !x.Finished && x.Blocks > 0))
        {
            entry.Blocks = 0;
            entry.NotBefore = null;
        }
    }

    public void Restart()
    {
        foreach (Entry entry in Entries.Where(x => x.Finished))
            Reset(entry);
    }

    private static void Reset(Entry entry)
    {
        entry.Finished = false;
        entry.Count = 0;
        entry.Worked = TimeSpan.Zero;
        entry.Failures = 0;
        entry.Blocks = 0;
    }
}
