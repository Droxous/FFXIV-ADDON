namespace Questionable.Controller.Steps.Common;

internal static class WaitCondition
{
    internal sealed record Task(Func<bool> Predicate, string Description) : ITask
    {
        // Goes on without it after this long.
        public TimeSpan? Limit { get; init; }
        public bool FightsBack { get; init; }
        public override string ToString() => Description;
    }

    // An enemy that nobody fights would keep this from ever ending.
    internal static Task NotInCombat(ICondition condition) => new(() => !condition[ConditionFlag.InCombat], "Wait(not in combat)")
    {
        Limit = TimeSpan.FromSeconds(20),
        FightsBack = true,
    };

    internal sealed class Executor : TaskExecutor<Task>
    {
        private DateTime _continueAt = DateTime.MaxValue;
        private DateTime _startedAt;

        protected override bool Start()
        {
            _startedAt = DateTime.Now;
            return !Task.Predicate();
        }

        public override ETaskResult Update()
        {
            if (_continueAt == DateTime.MaxValue)
            {
                if (Task.Predicate() || DateTime.Now - _startedAt > Task.Limit)
                    _continueAt = DateTime.Now.AddSeconds(0.5);
            }

            return DateTime.Now >= _continueAt ? ETaskResult.TaskComplete : ETaskResult.StillRunning;
        }

        public override bool ShouldInterruptOnDamage() => Task.FightsBack;
    }
}
