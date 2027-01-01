namespace Questionable.Controller.Recovery;

// Whoever looks for a dungeon to level in leaves out one that just didn't work. Otherwise the same one fails all night.
[RegisterSingleton]
internal sealed class FailedDuties
{
    internal static readonly TimeSpan FirstRest = TimeSpan.FromHours(2);
    internal static readonly TimeSpan LongestRest = TimeSpan.FromHours(16);
    // For one that was never entered. That is often over soon.
    internal static readonly TimeSpan ShortRest = TimeSpan.FromMinutes(30);
    // When nothing else is left, one that still rests may be tried again after this.
    internal static readonly TimeSpan RetryWait = TimeSpan.FromMinutes(15);
    private readonly Dictionary<uint, (TimeSpan Pause, DateTime At)> _failed = [];

    // Every failure in a row makes it wait twice as long.
    public TimeSpan Failed(uint cfcId, DateTime now, bool entered = true)
    {
        (TimeSpan first, TimeSpan longest) = entered ? (FirstRest, LongestRest) : (ShortRest, FirstRest);
        TimeSpan rest = _failed.TryGetValue(cfcId, out var before) ? before.Pause * 2 : first;
        rest = rest < first ? first : rest > longest ? longest : rest;
        _failed[cfcId] = (rest, now);
        return rest;
    }

    public void Worked(uint cfcId) => _failed.Remove(cfcId);

    public void Clear() => _failed.Clear();

    public bool Rests(uint cfcId, DateTime now) => RestsUntil(cfcId) is { } until && now < until;

    public DateTime? RestsUntil(uint cfcId) => _failed.TryGetValue(cfcId, out var failed) ? failed.At + failed.Pause : null;

    public DateTime? FailedAt(uint cfcId) => _failed.TryGetValue(cfcId, out var failed) ? failed.At : null;
}
