namespace Questionable.Controller.Planning;

// How long another plugin that is busy, or doesn't answer, keeps the plan from starting something.
internal sealed class BusyWatch
{
    internal static readonly TimeSpan TellAfter = TimeSpan.FromSeconds(10);
    internal static readonly TimeSpan Limit = TimeSpan.FromMinutes(10);
    // Further than that, and it's really at work.
    private const float MoveThreshold = 5;

    private string? _plugin;
    private DateTime _from;
    private DateTime _since;
    private Vector3 _at;
    private bool _told;

    // It has been busy for so long that what doesn't need it goes on.
    public bool IsPast { get; private set; }

    // Plugin: null when none is busy. True once when it's time to tell the player.
    public bool Update(string? plugin, Vector3 at, DateTime now)
    {
        if (plugin != _plugin)
        {
            (_plugin, _from, _since, _at) = (plugin, now, now, at);
            _told = IsPast = false;
        }

        if (plugin == null)
            return false;

        if (Vector3.Distance(at, _at) > MoveThreshold)
            (_since, _at) = (now, at);
        if (now - _since >= Limit)
            IsPast = true;
        if (_told || now - _from < TellAfter)
            return false;

        return _told = true;
    }

    // Something else keeps the plan waiting, such as a duty or a fight.
    public void Restart(DateTime now)
    {
        if (!IsPast)
            _since = now;
    }

    public void Reset() => Update(plugin: null, default, default);
}
