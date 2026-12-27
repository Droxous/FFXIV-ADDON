// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Which goal is next, and which ones are finished or on hold.
internal sealed class PlanProgress(IEnumerable<PlanGoal> goals)
{
    internal const int MaxFailures = 3;
    private static readonly TimeSpan[] Holds = [TimeSpan.FromMinutes(15), TimeSpan.FromMinutes(45), TimeSpan.FromHours(2)];

    internal sealed class Entry(PlanGoal goal)
    {
        public PlanGoal Goal { get; } = goal;
        public int Count { get; set; }
        public TimeSpan Worked { get; set; }
        public int Failures { get; set; }
        public int Holds { get; set; }
        public DateTime? NotBefore { get; set; }
        public bool Finished { get; set; }
        public string? Note { get; set; }

        public bool IsLimitReached =>
            Goal.Count > 0 && Count >= Goal.Count ||
            Goal.Minutes > 0 && Goal.Kind != EGoal.Command && Worked >= TimeSpan.FromMinutes(Goal.Minutes);
    }

    public IReadOnlyList<Entry> Entries { get; } = [.. goals.Where(x => x.Enabled).Select(x => new Entry(x))];

    // Set while nothing but failures happen.
    public DateTime? FailingSince { get; private set; }

    public bool AllFinished => Entries.All(x => x.Finished);

    public DateTime? NextTry => Entries.Where(x => !x.Finished).Min(x => x.NotBefore);

    // The list is in order of importance, so an earlier goal that was on hold goes first again.
    public Entry? Next(DateTime now) => Entries.FirstOrDefault(x => !x.Finished && (x.NotBefore == null || x.NotBefore <= now));

    public bool HasOther(Entry entry, DateTime now) =>
        Entries.Any(x => x != entry && !x.Finished && (x.NotBefore == null || x.NotBefore <= now));

    public void Succeeded(Entry entry, int count)
    {
        entry.Count += count;
        entry.Failures = 0;
        entry.Holds = 0;
        entry.NotBefore = null;
        entry.Note = null;
        FailingSince = null;
    }

    // True once the goal is put on hold.
    public bool Failed(Entry entry, DateTime now, string reason)
    {
        FailingSince ??= now;
        entry.Note = reason;
        if (++entry.Failures < MaxFailures)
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

    public static void Finish(Entry entry, string? note)
    {
        entry.Finished = true;
        entry.NotBefore = null;
        entry.Note = note;
    }

    public void Restart()
    {
        foreach (Entry entry in Entries)
        {
            entry.Finished = false;
            entry.Count = 0;
            entry.Worked = TimeSpan.Zero;
            entry.Failures = 0;
        }
    }
}
