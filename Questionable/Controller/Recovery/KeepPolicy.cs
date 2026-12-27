// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Decides whether a stopped run goes on, and how.
internal sealed class KeepPolicy(TimeProvider? timeProvider = null)
{
    internal sealed record Facts(EStopCause Cause, ElementId? Quest, byte Sequence);

    private const int TriesPerSequence = 2;

    private static readonly TimeSpan[] Backoff =
    [
        TimeSpan.FromSeconds(15), TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(2),
        TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10),
    ];

    private static readonly TimeSpan[] Rounds =
        [TimeSpan.FromMinutes(2), TimeSpan.FromMinutes(5), TimeSpan.FromMinutes(10), TimeSpan.FromMinutes(15)];

    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private readonly Dictionary<(ElementId, byte), int> _failures = [];
    private readonly HashSet<(ElementId, byte)> _seen = [];
    private long? _lastProgress;
    private int _inARow;
    private int _rounds;

    public TimeSpan WithoutProgress => _lastProgress is { } at ? _clock.GetElapsedTime(at) : TimeSpan.Zero;

    public void Begin()
    {
        Reset();
        _lastProgress = _clock.GetTimestamp();
    }

    public void Reset()
    {
        _failures.Clear();
        _seen.Clear();
        _lastProgress = null;
        _inARow = 0;
        _rounds = 0;
    }

    // Going back to an earlier quest sequence isn't progress, so each one counts once.
    public void Observe(ElementId quest, byte sequence)
    {
        if (!_seen.Add((quest, sequence)))
            return;
        _lastProgress = _clock.GetTimestamp();
        // Picking up another quest after a failure proves nothing about the run yet.
        if (sequence == 0)
            return;
        _inARow = 0;
        _rounds = 0;
    }

    public EKeep Decide(Facts stop, bool hasSkipped, bool maySkip, TimeSpan giveUpAfter, out TimeSpan wait)
    {
        wait = TimeSpan.Zero;
        if (stop.Cause is EStopCause.Player or EStopCause.Finished ||
            stop.Cause == EStopCause.NothingLeft && !hasSkipped ||
            WithoutProgress >= giveUpAfter)
            return EKeep.LeaveStopped;

        if (stop.Cause == EStopCause.NothingLeft)
        {
            wait = Rounds[Math.Min(_rounds++, Rounds.Length - 1)];
            // Each round gets a clean try at everything skipped before.
            _failures.Clear();
            return EKeep.WaitRound;
        }

        wait = Backoff[Math.Min(_inARow++, Backoff.Length - 1)];
        if (stop.Quest is not { } quest)
            return EKeep.Restart;

        int failures = _failures[(quest, stop.Sequence)] = _failures.GetValueOrDefault((quest, stop.Sequence)) + 1;
        if (!maySkip || failures < TriesPerSequence && stop.Cause != EStopCause.Hopeless)
            return EKeep.Restart;

        wait = Backoff[0];
        return EKeep.SetAside;
    }
}
