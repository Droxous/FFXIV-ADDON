// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.ClientState.Objects.SubKinds;
using Dalamud.Game.ClientState.Objects.Types;
using Callback = ECommons.Automation.Callback;
using ECommons.Automation.UIInput;
using ECommons.ExcelServices;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using static Questionable.Data.LeveBook;

namespace Questionable.Controller.Steps.Activities;

// Starts a gathering leve at its first spot and goes from spot to spot until it is done.
internal static class LeveGather
{
    internal sealed record Task(Leve Leve, Route Route) : ITask
    {
        public override string ToString() => $"GatherLeve({Leve.Name})";
    }

    // Raises the chance to gather something: by 50, 15 and 5 percent.
    internal static readonly (int Level, int Gp, int Bonus, uint Miner, uint Botanist)[] Boosts =
        [(4, 50, 5, 235, 218), (5, 100, 15, 237, 220), (10, 250, 50, 295, 294)];

    // The cheapest that makes it certain, or else the strongest there is.
    internal static uint? PickBoost(Job job, int level, uint gp, int chance)
    {
        var usable = Boosts.Where(x => level >= x.Level && gp >= x.Gp).ToList();
        if (chance >= 100 || usable.Count == 0)
            return null;

        var boost = usable.FirstOrDefault(x => chance + x.Bonus >= 100, usable[^1]);
        return job == Job.MIN ? boost.Miner : boost.Botanist;
    }

    internal sealed unsafe class Executor(
        MovementController movement,
        GameFunctions gameFunctions,
        ICondition condition,
        IObjectTable objectTable,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider, IWalkFailureAware
    {
        private const uint RateUp = 218;
        private const float Reach = 3;
        private const float Seen = 40;
        private const int TriesEach = 3;
        private static readonly TimeSpan StartLimit = TimeSpan.FromSeconds(75);
        // Leves end by themselves after 20 minutes or less.
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(22);
        private readonly HashSet<Spot> _used = [];
        private readonly Dictionary<Spot, int> _fails = [];
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private bool _started;
        private Spot? _spot;

        protected override bool Start()
        {
            _used.Clear();
            _fails.Clear();
            _started = condition[ConditionFlag.BoundByDuty];
            _giveUpAt = DateTime.Now + (_started ? Limit : StartLimit);
            _nextTry = DateTime.MinValue;
            _spot = null;
            return LeveFunctions.IsAccepted(Task.Leve.Id) && !LeveFunctions.IsDone(Task.Leve.Id);
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry || objectTable[0] is not IPlayerCharacter player ||
                condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51))
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddMilliseconds(500);

            bool inLeve = condition[ConditionFlag.BoundByDuty];
            if (!_started && inLeve)
            {
                logger.LogInformation("The leve '{Leve}' started", Task.Leve.Name);
                _started = true;
                _giveUpAt = DateTime.Now + Limit;
                _nextTry = DateTime.Now.AddSeconds(2);
                return ETaskResult.StillRunning;
            }

            if (_started && (LeveFunctions.IsDone(Task.Leve.Id) || LeveFunctions.HasFailed(Task.Leve.Id) || !inLeve))
                return End(inLeve);

            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LF("The levequest '{0}' didn't start or end.", Task.Leve.Name));

            if (!_started)
                Begin();
            else if (condition[ConditionFlag.Gathering])
                Gather(player);
            else
                GoOn(player);
            return ETaskResult.StillRunning;
        }

        private ETaskResult End(bool inLeve)
        {
            if (movement.Destination != null)
                movement.Stop();
            // Offers the way back to the levemete.
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
            {
                yesno.Yes();
                _nextTry = DateTime.Now.AddSeconds(3);
                return ETaskResult.StillRunning;
            }

            if (inLeve || gameFunctions.IsOccupied())
                return ETaskResult.StillRunning;
            if (!LeveFunctions.IsDone(Task.Leve.Id))
                throw new TaskException(_LF("The levequest '{0}' failed.", Task.Leve.Name));
            return ETaskResult.TaskComplete;
        }

        private void Begin()
        {
            _nextTry = DateTime.Now.AddSeconds(1);
            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else if (GenericHelpers.TryGetAddonByName("GuildLeveDifficulty", out AtkUnitBase* difficulty) && difficulty->IsVisible && difficulty->IsReady)
            {
                // The lowest one, as it stands.
                Callback.Fire(difficulty, true, 3, 0);
                AtkComponentButton* confirm = difficulty->GetComponentButtonById(7);
                if (confirm != null && confirm->IsEnabled)
                    confirm->ClickAddonButton(difficulty);
            }
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
                yesno.Yes();
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.JournalDetail>(out var detail) && detail.IsAddonReady && detail.CanInitiate)
                detail.Initiate();
            else if (EzThrottler.Throttle("LeveGather.Journal", 5000))
                AgentQuestJournal.Instance()->OpenForQuest(Task.Leve.Id, 2, keepOpen: true);
        }

        private void GoOn(IPlayerCharacter player)
        {
            foreach (Spot spot in Task.Route.Spots)
                if (Vector3.Distance(player.Position, spot.Position) < Seen && Find(spot) is { IsTargetable: false })
                    _used.Add(spot);

            if (_spot == null || _used.Contains(_spot))
            {
                if (movement.Destination != null)
                    movement.Stop();
                _spot = Next(player);
                if (_spot == null)
                {
                    logger.LogInformation("Every spot of '{Leve}' is used up, starting over", Task.Leve.Name);
                    _used.Clear();
                    _fails.Clear();
                    _nextTry = DateTime.Now.AddSeconds(3);
                    return;
                }
            }

            if (Vector3.Distance(player.Position, _spot.Position) > Reach + (player.HitboxRadius / 2))
            {
                Walk(_spot);
                return;
            }

            if (movement.Destination != null)
                movement.Stop();
            _nextTry = DateTime.Now.AddSeconds(1);
            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else if (Find(_spot) is { IsTargetable: true } node)
            {
                gameFunctions.InteractWith(node);
                _nextTry = DateTime.Now.AddSeconds(2);
                Fail(_spot);
            }
            else
                _used.Add(_spot);
        }

        private Spot? Next(IPlayerCharacter player) => Task.Route.Spots.Where(x => !_used.Contains(x))
            .OrderByDescending(x => Find(x) is { IsTargetable: true })
            .ThenBy(x => Vector3.Distance(x.Position, player.Position)).FirstOrDefault();

        private IGameObject? Find(Spot spot) => objectTable
            .FirstOrDefault(x => GameFunctions.GetBaseId(x) == spot.DataId && Vector3.Distance(x.Position, spot.Position) < 5);

        // Also counts the tries to use it, so a spot that can't be used from there isn't tried forever.
        private void Fail(Spot spot)
        {
            _fails[spot] = _fails.GetValueOrDefault(spot) + 1;
            if (_fails[spot] <= TriesEach)
                return;

            logger.LogInformation("Leaving out the spot at {Position}", spot.Position);
            _used.Add(spot);
        }

        private void Walk(Spot spot)
        {
            if (movement.IsPathRunning || movement.Destination != null)
                return;

            _nextTry = DateTime.Now.AddSeconds(1);
            Fail(spot);
            movement.NavigateTo(EMovementType.Quest, dataId: null, spot.Position, new() { StopDistance = Reach - 0.5f, VerticalStopDistance = Reach });
        }

        private void Gather(IPlayerCharacter player)
        {
            if (condition[ConditionFlag.ExecutingGatheringAction] ||
                !GenericHelpers.TryGetAddonMaster<AddonMaster.Gathering>(out var window) || !window.IsAddonReady || window.CurrentIntegrity == 0 ||
                window.GatheredItems.Where(x => x.ItemID != 0 && x.IsEnabled)
                    .OrderByDescending(x => x.GatherChance).ThenByDescending(x => x.ItemLevel).FirstOrDefault() is not { } item)
                return;

            if (_spot != null)
                _fails.Remove(_spot);
            if (player.StatusList.All(x => x.StatusId != RateUp) &&
                PickBoost(Task.Leve.Job, player.Level, player.CurrentGp, item.GatherChance) is { } boost &&
                ActionManager.Instance()->GetActionStatus(ActionType.Action, boost) == 0)
                ActionManager.Instance()->UseAction(ActionType.Action, boost);
            else
                item.Gather();
            _nextTry = DateTime.Now.AddSeconds(1);
        }

        public void OnWalkFailed()
        {
            _nextTry = DateTime.Now.AddSeconds(2);
            if (_spot != null)
                Fail(_spot);
        }

        public void StopNow()
        {
            if (movement.Destination != null)
                movement.Stop();
        }

        public string GetDebugState() => _started
            ? _LF("{0}: {1} of {2} spots used", Task.Leve.Name, _used.Count, Task.Route.Spots.Count)
            : _LF("Starting {0}", Task.Leve.Name);

        public override bool ShouldInterruptOnDamage() => false;
    }
}
