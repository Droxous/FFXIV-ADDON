using static Questionable.Controller.Steps.ITaskExecutor;
namespace Questionable.Controller.Steps.Shared;

internal static class CustomDelivery
{
    internal sealed record Task(uint Npc, Configuration.EDeliveryItem Item) : ITask
    {
        public override string ToString() => $"CustomDelivery({Npc}, {Item})";
    }

    internal sealed class Executor(SatisfyIpc satisfy, ILogger<Executor> logger) : TaskExecutor<Task>, IStoppable
    {
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(20);
        private DateTime _startedAt;

        protected override bool Start()
        {
            _startedAt = DateTime.Now;
            if (satisfy.Start(Task.Npc, Task.Item))
            {
                logger.LogInformation("Satisfy is doing custom delivery NPC {Npc}", Task.Npc);
                return true;
            }

            logger.LogInformation("Satisfy skipped custom delivery NPC {Npc}", Task.Npc);
            return false;
        }

        public override ETaskResult Update()
        {
            if (!satisfy.IsInstalled)
                throw new TaskException(_LE("Satisfy was turned off during a custom delivery"));
            if (!satisfy.IsBusy)
                return ETaskResult.TaskComplete;
            if (DateTime.Now - _startedAt < Limit)
                return ETaskResult.StillRunning;

            satisfy.Stop();
            throw new TaskException(_LE("Satisfy didn't finish the custom delivery within {0} minutes", (int)Limit.TotalMinutes));
        }

        public void StopNow()
        {
            if (satisfy.IsBusy)
                satisfy.Stop();
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
