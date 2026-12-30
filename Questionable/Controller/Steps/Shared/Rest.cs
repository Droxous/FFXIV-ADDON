using Dalamud.Game.ClientState.Objects.SubKinds;
using Questionable.Controller.Steps.Activities;

namespace Questionable.Controller.Steps.Shared;

// Health comes back quickly outside of fights, so nobody has to start one half dead.
internal static class Rest
{
    private const float Enough = 0.95f;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(40);

    internal sealed class Factory(FightMemory fightMemory, Configuration configuration) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            bool fight = step is { InteractionType: EInteractionType.Combat, EnemySpawnType: not EEnemySpawnType.FinishCombatIfAny };
            // Food also gives more health, which a fight that was lost before can use.
            if ((fight || step.InteractionType == EInteractionType.SinglePlayerDuty) &&
                fightMemory.Of(quest.Id, sequence.Sequence).Deaths > 0 && Food.IsNeeded(configuration.Plan.FoodId))
                yield return new Food.Task(configuration.Plan.FoodId) { Optional = true };
            if (fight)
                yield return new Task(quest.Id, sequence.Sequence);
        }
    }

    internal sealed record Task(ElementId Quest, int Sequence) : ITask
    {
        public override string ToString() => "Rest";
    }

    internal static bool IsNeeded(float health, bool resting, TimeSpan rested, float low) => health < (resting ? Enough : low) && rested < Longest;

    internal sealed class Executor(IObjectTable objectTable, FightMemory fightMemory, ICondition condition, ILogger<Executor> logger) : TaskExecutor<Task>
    {
        private DateTime _since;

        private float Health => objectTable[0] is IPlayerCharacter { MaxHp: > 0 } player ? (float)player.CurrentHp / player.MaxHp : 1;

        private float Low => fightMemory.Of(Task.Quest, Task.Sequence).RestsBelow;

        protected override bool Start()
        {
            _since = DateTime.Now;
            if (condition[ConditionFlag.InCombat] || !IsNeeded(Health, resting: false, TimeSpan.Zero, Low))
                return false;

            logger.LogInformation("Resting before the fight, health is at {Health:P0}", Health);
            return true;
        }

        public override ETaskResult Update() =>
            IsNeeded(Health, resting: true, DateTime.Now - _since, Low) ? ETaskResult.StillRunning : ETaskResult.TaskComplete;

        public override bool ShouldInterruptOnDamage() => true;
    }
}
