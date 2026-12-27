// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.SubKinds;

namespace Questionable.Controller.Steps.Shared;

// Health comes back quickly outside of fights, so nobody has to start one half dead.
internal static class Rest
{
    private const float Enough = 0.95f;
    private static readonly TimeSpan Longest = TimeSpan.FromSeconds(40);

    internal sealed class Factory : SimpleTaskFactory
    {
        public override ITask? CreateTask(Quest quest, QuestSequence sequence, QuestStep step) =>
            step is { InteractionType: EInteractionType.Combat, EnemySpawnType: not EEnemySpawnType.FinishCombatIfAny } 
                ? new Task(quest.Id, sequence.Sequence)
                : null;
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
