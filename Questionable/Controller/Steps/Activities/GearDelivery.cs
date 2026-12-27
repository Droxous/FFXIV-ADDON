// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.GameUi;
using Questionable.Controller.Steps.Movement;
using Questionable.Controller.Steps.Shared;
using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Steps.Activities;

// Hands in dungeon gear at the own Grand Company, so full bags don't end a night of dungeons. AutoRetainer does the
// hand-in and keeps what its own settings protect.
internal static class GearDelivery
{
    // Expert deliveries open at Sergeant Second Class.
    private const int NeededRank = 6;

    private static readonly Dictionary<GrandCompany, (uint Territory, Vector3 Position, uint Officer)> Officers = new()
    {
        [GrandCompany.Maelstrom] = (128, new(94.02183f, 40.27537f, 74.475525f), 1002388),
        [GrandCompany.TwinAdder] = (132, new(-68.678566f, -0.5015295f, -8.470145f), 1002394),
        [GrandCompany.ImmortalFlames] = (130, new(-142.82619f, 4.0999994f, -106.31349f), 1002391),
    };

    // AutoRetainer answers the windows meanwhile.
    internal static bool Active { get; private set; }

    internal sealed record Task : ITask
    {
        public override string ToString() => "DeliverGear";
    }

    // The bags can stay below the limit because of things that are no gear.
    private static readonly TimeSpan TripEvery = TimeSpan.FromMinutes(40);
    private static readonly BetweenQuests.Backoff Retry = new();
    private static int _freeBefore;

    // The same trip between two quests, for runs that aren't a plan and the hours a plan spends on the story.
    internal sealed class Factory(
        Configuration configuration,
        AutoRetainerIpc autoRetainer,
        QuestFunctions questFunctions,
        GameFunctions gameFunctions,
        ICondition condition,
        QuestPriorityManager priorityManager) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (configuration.Plan.DeliverGearBelow <= 0 || Retry.Waiting ||
                Inventory.FreeSlots() >= configuration.Plan.DeliverGearBelow || !autoRetainer.IsReady() ||
                !BetweenQuests.CanDetour(quest, step, questFunctions, condition, gameFunctions, priorityManager) ||
                Tasks() is not { } tasks)
                return [];

            _freeBefore = Inventory.FreeSlots();
            return [.. tasks, new Done()];
        }
    }

    internal sealed record Done : IOptionalGroupEnd
    {
        public bool RetryStep => true;

        public void OnFailed(Exception exception)
        {
            Active = false;
            Retry.Failed();
            Svc.Chat.Print(_LF("Couldn't hand in your gear: {0}. Carrying on; trying again later.",
                exception.Message.TrimEnd('.')), CommandHandler.MessageTag, CommandHandler.TagColor);
        }

        public override string ToString() => "DeliverGearDone";
    }

    internal sealed class DoneExecutor : TaskExecutor<Done>
    {
        protected override bool Start()
        {
            // Nothing in the bags was gear to hand in, so going again soon wouldn't help either.
            if (Inventory.FreeSlots() <= _freeBefore)
                Retry.Failed();
            else
                Retry.Rest(TripEvery);
            return true;
        }

        public override ETaskResult Update() => ETaskResult.RetryStep;
        public override bool ShouldInterruptOnDamage() => false;
    }

    internal static unsafe List<ITask>? Tasks()
    {
        PlayerState* player = PlayerState.Instance();
        return player->GetGrandCompanyRank() >= NeededRank && Officers.TryGetValue((GrandCompany)player->GrandCompany, out var officer)
            ? [new Travel.Task(officer.Territory, officer.Position, officer.Officer), new MountStep.UnmountTask(), new Task()]
            : null;
    }

    internal sealed class Executor(AutoRetainerIpc autoRetainer, GameFunctions gameFunctions, ILogger<Executor> logger)
        : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private static readonly TimeSpan StartTime = TimeSpan.FromSeconds(30);
        private static readonly TimeSpan GiveUpAfter = TimeSpan.FromMinutes(12);
        private static readonly TimeSpan Settle = TimeSpan.FromSeconds(3);

        private DateTime _startedAt;
        private DateTime? _idleSince;
        private bool _seenBusy;
        private int _freeBefore;

        protected override bool Start()
        {
            _startedAt = DateTime.Now;
            _idleSince = null;
            _seenBusy = false;
            _freeBefore = Inventory.FreeSlots();
            if (!autoRetainer.StartDelivery())
                throw new TaskException(_LE("AutoRetainer couldn't start the gear delivery"));
            Active = true;
            return true;
        }

        public override ETaskResult Update()
        {
            TimeSpan time = DateTime.Now - _startedAt;
            if (time > GiveUpAfter)
            {
                StopNow();
                throw new TaskException(_LE("AutoRetainer didn't finish the gear delivery within {0} minutes", (int)GiveUpAfter.TotalMinutes));
            }

            if (autoRetainer.IsBusy)
            {
                _seenBusy = true;
                _idleSince = null;
                return ETaskResult.StillRunning;
            }

            if (!_seenBusy)
            {
                if (time < StartTime)
                    return ETaskResult.StillRunning;

                Active = false;
                throw new TaskException(_LE("AutoRetainer didn't start the gear delivery"));
            }

            _idleSince ??= DateTime.Now;
            if (DateTime.Now - _idleSince < Settle)
                return ETaskResult.StillRunning;

            if (gameFunctions.IsOccupied() && DateTime.Now - _idleSince < StartTime)
            {
                if (EzThrottler.Throttle("GearDelivery.Close", 1000))
                    OpenMenus.CloseAll();
                return ETaskResult.StillRunning;
            }

            Active = false;
            logger.LogInformation("Gear delivered, {Before} to {After} free slots", _freeBefore, Inventory.FreeSlots());
            return ETaskResult.TaskComplete;
        }

        public void StopNow()
        {
            Active = false;
            if (autoRetainer.IsBusy)
                autoRetainer.StopTasks();
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
