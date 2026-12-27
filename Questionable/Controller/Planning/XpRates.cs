// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Planning;

// How much XP per hour each way to level really brought, with the travel, the waiting and what failed.
internal sealed class XpRates
{
    // Another level gets different XP, so older numbers say little.
    internal const int LevelsValid = 3;
    // Less than this may have been luck.
    internal static readonly TimeSpan Enough = TimeSpan.FromMinutes(10);

    internal readonly record struct Key(ulong Character, int Job, JobLeveling.EWay Way);

    private readonly record struct Sample(int Level, long Xp, TimeSpan Time);

    private readonly Dictionary<Key, Sample> _samples = [];

    public void Note(Key key, int level, long xp, TimeSpan time)
    {
        Sample old = _samples.TryGetValue(key, out Sample known) && IsValid(known, level) ? known : new(level, 0, TimeSpan.Zero);
        _samples[key] = old with { Xp = old.Xp + Math.Max(0, xp), Time = old.Time + time };
    }

    // Null: not tried for long enough at about this level.
    public double? PerHour(Key key, int level) =>
        _samples.TryGetValue(key, out Sample sample) && IsValid(sample, level) && sample.Time >= Enough ? sample.Xp / sample.Time.TotalHours : null;

    private static bool IsValid(Sample sample, int level) => level >= sample.Level && level - sample.Level <= LevelsValid;
}
