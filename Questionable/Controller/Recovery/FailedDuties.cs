namespace Questionable.Controller.Recovery;

// Whoever looks for a dungeon to level in leaves out one that just didn't work. Otherwise the same one fails all night.
[RegisterSingleton]
internal sealed class FailedDuties
{
    internal static readonly TimeSpan FirstRest = TimeSpan.FromHours(2);
    internal static readonly TimeSpan LongestRest = TimeSpan.FromHours(16);
    private readonly Dictionary<uint, (TimeSpan Pause, DateTime Until)> _failed = [];

    // Every failure in a row makes it wait twice as long.
    public TimeSpan Failed(uint cfcId, DateTime now)
    {
        TimeSpan rest = _failed.TryGetValue(cfcId, out var before) ? before.Pause * 2 : FirstRest;
        if (rest > LongestRest)
            rest = LongestRest;
        _failed[cfcId] = (rest, now + rest);
        return rest;
    }

    public void Worked(uint cfcId) => _failed.Remove(cfcId);

    public bool Rests(uint cfcId, DateTime now) => _failed.TryGetValue(cfcId, out var failed) && now < failed.Until;
}
