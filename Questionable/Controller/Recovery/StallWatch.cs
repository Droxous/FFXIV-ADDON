// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Notices a fight in which the character just stands there, or hits something that can't be hurt.
internal sealed class StallWatch
{
    internal static readonly TimeSpan Useless = TimeSpan.FromSeconds(20);
    private const float Moved = 1;

    private Vector3? _position;
    private (ulong Id, uint Health) _target;
    private DateTime _idleSince;
    private DateTime _uselessSince;

    // Acting: an attack or a spell just now. Allies hurt the target as well, so its health alone doesn't say much.
    public bool Update(Vector3 position, (ulong Id, uint Health) target, bool acting, TimeSpan patience, DateTime now)
    {
        bool moved = _position is not { } before || Vector3.Distance(before, position) > Moved;
        if (moved)
            _position = position;
        if (moved || acting)
            _idleSince = now;
        if (moved || target.Id == _target.Id && target.Health < _target.Health)
            _uselessSince = now;
        _target = target;
        return now - _idleSince >= patience || now - _uselessSince >= Useless;
    }

    public void Reset() => _position = null;
}
