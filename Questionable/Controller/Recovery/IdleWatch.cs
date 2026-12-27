// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Notices a run that is on but does nothing, which no single step looks out for.
internal sealed class IdleWatch(TimeProvider? timeProvider = null, float radius = IdleWatch.MoveThreshold)
{
    internal const float MoveThreshold = 1f;

    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private object? _task;
    private Vector3 _position;
    private long? _since;

    public TimeSpan Idle => _since is { } since ? _clock.GetElapsedTime(since) : TimeSpan.Zero;

    public bool Update(object? task, Vector3 position, bool busy, TimeSpan limit)
    {
        if (busy || _since == null || !ReferenceEquals(task, _task) || Vector3.Distance(position, _position) > radius)
        {
            _task = task;
            _position = position;
            _since = _clock.GetTimestamp();
            return false;
        }

        if (Idle < limit)
            return false;

        Reset();
        return true;
    }

    public void Reset()
    {
        _since = null;
        _task = null;
    }
}
