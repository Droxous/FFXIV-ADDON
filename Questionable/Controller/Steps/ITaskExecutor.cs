namespace Questionable.Controller.Steps;

internal interface ITaskExecutor
{
    ITask CurrentTask { get; }
    public InteractionProgressContext? ProgressContext { get; }

    Type GetTaskType();

    bool Start(ITask task);

    bool ShouldInterruptOnDamage();

    bool WasInterrupted();

    ETaskResult Update();

    internal interface IStoppable : ITaskExecutor
    {
        void StopNow();
    }

    internal interface IExtraTaskCreator : ITaskExecutor
    {
        IEnumerable<ITask> CreateExtraTasks();
    }

    // Works in windows that the game counts as being busy, so it goes on while they are open.
    internal interface IWindowWorker : ITaskExecutor
    {
        bool WorksInWindow => true;
    }

    internal interface IDebugStateProvider : ITaskExecutor
    {
        string? GetDebugState();
    }
}
