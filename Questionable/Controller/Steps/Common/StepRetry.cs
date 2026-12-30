namespace Questionable.Controller.Steps.Common;

internal static class StepRetry
{
    internal sealed record Task(TimeSpan Wait) : ITask
    {
        public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"RetryStep(in {Wait.TotalSeconds:0} s)");
    }

    internal sealed class Executor(Pauses pauses) : TaskExecutor<Task>, ITaskExecutor.IDebugStateProvider
    {
        private DateTime _at;

        protected override bool Start()
        {
            _at = DateTime.Now + Task.Wait;
            pauses.NoteTrouble(DateTime.Now);
            return true;
        }

        public override ETaskResult Update() => DateTime.Now >= _at ? ETaskResult.RetryStep : ETaskResult.StillRunning;

        public string GetDebugState() => _LF("Trying this step again in {0} s", Math.Max(0, (int)Math.Ceiling((_at - DateTime.Now).TotalSeconds)));

        // Something can attack during the wait.
        public override bool ShouldInterruptOnDamage() => true;
    }
}
