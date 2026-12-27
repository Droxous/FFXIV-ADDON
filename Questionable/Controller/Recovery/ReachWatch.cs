// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Notices a fighter who stays too far away. The combat plugin should walk, and only has weak attacks left when it doesn't.
internal sealed class ReachWatch
{
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(1.5);
    // Nobody gets to some enemies.
    internal const int MaxWalks = 4;
    private const float Closer = 1;

    private ulong _target;
    private float _nearest;
    private DateTime _since;
    private int _walks;

    public bool IsOut { get; private set; }

    public void Begin() => (_target, _walks, IsOut) = (0, 0, false);

    // The gap is between the hitboxes. Busy is a dodge or a cast that walking would spoil.
    public bool NeedsWalk(ulong target, float gap, float reach, bool busy, DateTime now)
    {
        IsOut = gap > reach;
        if (target != _target || !IsOut)
        {
            (_target, _nearest, _since, _walks) = (target, gap, now, 0);
            return false;
        }

        if (gap < _nearest - Closer)
            (_nearest, _since) = (gap, now);
        if (busy || now - _since < Patience || _walks >= MaxWalks)
            return false;

        _walks++;
        (_nearest, _since) = (gap, now);
        return true;
    }
}
