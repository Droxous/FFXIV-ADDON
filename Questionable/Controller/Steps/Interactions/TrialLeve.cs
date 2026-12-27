// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Movement;
using Leve = Questionable.Data.LeveBook.Leve;

namespace Questionable.Controller.Steps.Interactions;

// The levequest a quest asks for: takes it, goes there and does it.
internal static class TrialLeve
{
    // The levemete is near enough to stay where one is.
    private const float AtLevemete = 6;

    internal sealed class Factory(LeveBook book, ICondition condition) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (!TrialLeves.IsStep(quest.Id, step) || TrialLeves.Of(quest.Id) is not { } id || book.Find(id) is not { Fight: { } fight } leve ||
                LeveFunctions.IsDone(id))
                yield break;

            if (!condition[ConditionFlag.BoundByDuty])
            {
                if (!LeveFunctions.IsAccepted(id))
                {
                    yield return new Travel.Task(leve.Client.TerritoryId, leve.Client.Position, leve.Client.DataId, StopWithin: AtLevemete);
                    yield return new Accept(leve);
                }

                yield return new Travel.Task(fight.TerritoryId, fight.Start, null, 3);
            }

            yield return new LeveFight.Task(leve);
        }
    }

    internal sealed record Accept(Leve Leve) : ITask
    {
        public override string ToString() => $"AcceptLeve({Leve.Name})";
    }

    // Only talks to the levemete; TrialLeveWindow takes the levequest.
    internal sealed class AcceptExecutor(GameFunctions gameFunctions) : TaskExecutor<Accept>
    {
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
        private DateTime _giveUpAt;
        private DateTime _nextTry;

        protected override bool Start()
        {
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            return !LeveFunctions.IsAccepted(Task.Leve.Id);
        }

        public override ETaskResult Update()
        {
            if (LeveFunctions.IsAccepted(Task.Leve.Id))
                return ETaskResult.TaskComplete;
            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LF("The levemete didn't offer the levequest '{0}'.", Task.Leve.Name));
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;

            _nextTry = DateTime.Now.AddSeconds(4);
            gameFunctions.InteractWith(Task.Leve.Client.DataId);
            return ETaskResult.StillRunning;
        }

        public override bool ShouldInterruptOnDamage() => true;
    }
}
