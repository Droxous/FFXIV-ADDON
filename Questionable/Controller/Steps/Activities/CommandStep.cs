// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Steps.Activities;

// Runs chat commands, then leaves the character alone for a while so another plugin can work.
internal static class CommandStep
{
    internal sealed record Task(string Commands, TimeSpan Wait, string EndCommands) : ITask
    {
        public override string ToString() => $"Command({QuestStopPolicy.GetCommands(Commands).FirstOrDefault()})";
    }

    internal sealed class Executor(ICommandManager commands, ChatFunctions chat)
        : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider
    {
        private DateTime _until;
        private bool _ended;

        protected override bool Start()
        {
            _ended = false;
            _until = DateTime.Now + Task.Wait;
            Run(Task.Commands);
            return true;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _until)
                return ETaskResult.StillRunning;

            StopNow();
            return ETaskResult.TaskComplete;
        }

        public void StopNow()
        {
            if (_ended)
                return;

            _ended = true;
            Run(Task.EndCommands);
        }

        public string GetDebugState() => _LF("Leaving the character to your command for {0} more min",
            Math.Max(0, (int)Math.Ceiling((_until - DateTime.Now).TotalMinutes)));

        private void Run(string text)
        {
            foreach (string command in QuestStopPolicy.GetCommands(text))
                QuestStopPolicy.Run(command, commands.ProcessCommand, chat.ExecuteCommand);
        }

        // The other plugin may be fighting.
        public override bool ShouldInterruptOnDamage() => false;
    }
}
