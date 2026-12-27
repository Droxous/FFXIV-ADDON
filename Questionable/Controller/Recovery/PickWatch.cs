// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Some enemies can't be hurt until something else happens. The combat plugin knows better which ones to fight then.
internal sealed class PickWatch
{
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(8);
    internal static readonly TimeSpan Break = TimeSpan.FromSeconds(30);

    private ulong? _enemy;
    private uint _health;
    private DateTime _since;
    private DateTime _breakUntil;

    public bool MayFight(ulong? enemy, uint health, DateTime now)
    {
        if (now < _breakUntil)
            return false;

        if (enemy != _enemy || health < _health)
            (_enemy, _health, _since) = (enemy, health, now);
        if (enemy == null || now - _since < Patience)
            return true;

        _enemy = null;
        _breakUntil = now + Break;
        return false;
    }
}
