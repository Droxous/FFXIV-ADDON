// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Fates;
using Dalamud.Game.ClientState.Objects.SubKinds;
using Questionable.Controller.Planning;
using Questionable.Controller.Steps.Interactions;
using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Steps.Activities;

// Waits for the FATE a society quest wants and joins it. Others close by are done meanwhile, as some only come up after them.
internal static class SocietyFate
{
    internal sealed class Factory : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step) =>
            SocietyFates.IsStep(quest.Id, step) && SocietyFates.Of(quest.Id) is { } fate ? [new Task(fate, step.TerritoryId, step.Position!.Value)] : [];
    }

    internal sealed record Task(SocietyFates.Fate Fate, uint TerritoryId, Vector3 Spot) : ITask
    {
        public override string ToString() => $"SocietyFate({Fate.Name})";
    }

    internal const int LimitMinutes = 20;
    private const float Nearby = 200;

    // The wanted one comes first, however far along it is.
    internal static ushort? Pick(IReadOnlyCollection<(FatePick.Option Fate, float FromSpot)> running, ushort wanted, int level, Func<ushort, bool> avoid) =>
        running.Any(x => x.Fate.Id == wanted)
            ? wanted
            : FatePick.Best(running.Where(x => x.FromSpot <= Nearby && !x.Fate.Collects).Select(x => x.Fate), level, avoid)?.Id;

    internal sealed class Executor(
        IFateTable fateTable,
        IObjectTable objectTable,
        IClientState clientState,
        MovementController movement,
        FateHunt hunt,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IExtraTaskCreator, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider
    {
        private const float KeepNear = 30;
        private static readonly FateClock Clock = new(TimeSpan.FromMinutes(LimitMinutes));
        // A run that stands still in the same task for minutes counts as stuck.
        private static readonly TimeSpan LookAgain = TimeSpan.FromMinutes(1);
        private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);

        private DateTime _lookAgainAt;
        private DateTime _nextCheck;
        private DateTime _nextWalk;
        private (ushort Id, string Name)? _next;

        private bool HasItem => Inventory.Count(Task.Fate.ItemId) > 0;

        protected override bool Start()
        {
            _lookAgainAt = DateTime.Now + LookAgain;
            _nextCheck = _nextWalk = DateTime.MinValue;
            _next = null;
            if (!HasItem)
                return true;

            Clock.Clear(Task.Fate.Id);
            return false;
        }

        public override ETaskResult Update()
        {
            DateTime now = DateTime.Now;
            if (now < _nextCheck || objectTable[0] is not IPlayerCharacter player)
                return ETaskResult.StillRunning;

            _nextCheck = now + CheckEvery;
            if (HasItem)
            {
                Clock.Clear(Task.Fate.Id);
                StopNow();
                return ETaskResult.TaskComplete;
            }

            if (clientState.TerritoryType != Task.TerritoryId)
                throw new TaskException(_LE("Not in the zone of the FATE \"{0}\" anymore.", Task.Fate.Name));

            bool isOver = Clock.IsOver(Task.Fate.Id, now);
            if (Pick(Running(player), Task.Fate.Id, player.Level, x => isOver || hunt.ShouldAvoid(x)) is { } id)
            {
                _next = (id, fateTable.FirstOrDefault(x => x.FateId == id)?.Name.TextValue ?? Task.Fate.Name);
                logger.LogInformation("Joining FATE {Id} '{Name}' for the quest that wants '{Wanted}'", id, _next.Value.Name, Task.Fate.Name);
                StopNow();
                return ETaskResult.CreateNewTasks;
            }

            if (isOver)
                throw new TaskException(_LE("The FATE \"{0}\" didn't come up within {1} minutes.", Task.Fate.Name, LimitMinutes));

            if (movement.Destination == null && !movement.IsPathRunning && now >= _nextWalk &&
                FateStep.Executor.FlatDistance(player.Position, Task.Spot) > KeepNear)
            {
                _nextWalk = now.AddSeconds(5);
                movement.NavigateTo(EMovementType.Quest, dataId: null, Task.Spot, new() { StopDistance = KeepNear / 3, VerticalStopDistance = float.MaxValue });
            }

            return now >= _lookAgainAt && movement.Destination == null ? ETaskResult.CreateNewTasks : ETaskResult.StillRunning;
        }

        private List<(FatePick.Option, float)> Running(IGameObject player) =>
        [
            .. fateTable.Where(x => x.State == FateState.Running)
                .Select(x => (hunt.OptionFor(x, player.Position), FateStep.Executor.FlatDistance(x.Position, Task.Spot))),
        ];

        public IEnumerable<ITask> CreateExtraTasks() => _next is { } fate
            ? [new FateStep.Task(fate.Id, fate.Name), new Combat.Recheck(), Task with { }]
            : [Task with { }];

        public void StopNow()
        {
            if (movement.Destination != null)
                movement.Stop();
        }

        public string GetDebugState() => _LF("Waiting for the FATE \"{0}\"", Task.Fate.Name);

        public override bool ShouldInterruptOnDamage() => true;
    }
}
