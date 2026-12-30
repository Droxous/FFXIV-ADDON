namespace Questionable.Controller.Steps.Common;

internal abstract class DelayedTaskExecutor<T>(TimeSpan delay) : TaskExecutor<T>
where T : class, ITask
{
    private DateTime _continueAt;

    protected DelayedTaskExecutor()
        : this(TimeSpan.FromSeconds(5))
    {
    }

    protected TimeSpan Delay { get; set; } = delay;

    protected sealed override bool Start()
    {
        bool started = StartInternal();
        _continueAt = DateTime.Now.Add(Delay);
        return started;
    }

    protected abstract bool StartInternal();

    public override ETaskResult Update()
    {
        if (_continueAt >= DateTime.Now && !Worked)
            return ETaskResult.StillRunning;

        return UpdateInternal();
    }

    // The rest of the wait isn't needed.
    protected virtual bool Worked => false;

    protected virtual ETaskResult UpdateInternal() => ETaskResult.TaskComplete;
}
