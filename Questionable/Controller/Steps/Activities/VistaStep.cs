// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Steps.Activities;

// Records a spot of the sightseeing log: stands there and does its emote.
internal static class VistaStep
{
    internal sealed record Task(SightseeingLog.Vista Vista) : ITask
    {
        public override string ToString() => $"Vista({Vista.Index}, {Vista.Emote})";
    }

    internal sealed class Executor(ChatFunctions chat, GameFunctions gameFunctions, ICondition condition, ILogger<Executor> logger) : TaskExecutor<Task>
    {
        private const int MaxEmotes = 3;
        private static readonly TimeSpan EmoteTime = TimeSpan.FromSeconds(6);
        // It may still be a bit early.
        private static readonly TimeSpan OpenLimit = SightseeingLog.Hour * 1.5;
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private int _emotes;

        protected override bool Start()
        {
            _emotes = 0;
            _nextTry = DateTime.MinValue;
            _giveUpAt = DateTime.Now + OpenLimit;
            return !SightseeingLog.IsDone(Task.Vista);
        }

        public override ETaskResult Update()
        {
            if (SightseeingLog.IsDone(Task.Vista))
            {
                logger.LogInformation("Recorded '{Name}'", Task.Vista.Name);
                return ETaskResult.TaskComplete;
            }

            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;

            _nextTry = DateTime.Now.AddSeconds(1);
            if (!SightseeingLog.IsOpen(Task.Vista))
                return DateTime.Now < _giveUpAt
                    ? ETaskResult.StillRunning
                    : throw new TaskException(_LE("the time or the weather for it has passed"));
            // The round checks whether it was recorded.
            if (_emotes >= MaxEmotes)
                return ETaskResult.TaskComplete;

            if (condition[ConditionFlag.Mounted])
            {
                gameFunctions.Unmount();
                return ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.InCombat] || gameFunctions.IsOccupied())
                return ETaskResult.StillRunning;

            chat.UseEmote(Task.Vista.Emote);
            _emotes++;
            _nextTry = DateTime.Now + EmoteTime;
            return ETaskResult.StillRunning;
        }

        public override bool ShouldInterruptOnDamage() => true;
    }
}
