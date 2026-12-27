// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Notices a fight that gets nowhere: the enemy can't be reached, hurt or even found.
internal sealed class FightWatch
{
    internal static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan WalkOn = TimeSpan.FromSeconds(45);

    private (ulong Target, uint Health)? _last;
    private DateTime? _since;
    private DateTime _walkOnUntil;

    // For a while damage doesn't start the same fight again, so that the player gets away.
    public bool WalksOn(DateTime now) => now < _walkOnUntil;

    public void Begin()
    {
        _last = null;
        _since = null;
    }

    public bool IsHopeless(ulong? target, uint health, DateTime now)
    {
        bool hurt = _last is { } last && last.Target == target && health < last.Health;
        if (target is { } id)
            _last = (id, health);
        if (hurt || _since == null)
            _since = now;
        if (now - _since < Limit)
            return false;

        _walkOnUntil = now + WalkOn;
        return true;
    }
}
