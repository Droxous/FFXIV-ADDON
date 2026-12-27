// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Steps.Common;

// Last in a queue: a queue that emptied without it was cut short.
internal static class RoundEnd
{
    internal sealed record Task(Action Reached) : ITask
    {
        public override string ToString() => "RoundEnd";
    }

    internal sealed class Executor : TaskExecutor<Task>
    {
        protected override bool Start()
        {
            Task.Reached();
            return true;
        }

        public override ETaskResult Update() => ETaskResult.TaskComplete;
        public override bool ShouldInterruptOnDamage() => false;
    }
}
