using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.Game.UI;
using Questionable.Controller.Steps.Shared;
using static Questionable.Controller.Steps.ITaskExecutor;
namespace Questionable.Controller.Steps.Interactions;

internal static class Duty
{
    [Flags]
    internal enum Mode
    {
        None = 0 << 0,
        Support = 1 << 0,
        Trust = 1 << 1,
        Squadron = 1 << 2,
        Regular = 1 << 3,
        Trial = 1 << 4,
        Raid = 1 << 5,
        Variant = 1 << 6,
        NoviceHall = 1 << 7,
        // Only Tireless Duty has this one.
        Players = 1 << 8
    }

    // AutoDuty would wait forever on a Duty Support queue the duty doesn't have.
    internal static bool NeedsDutyFinder(Mode mode, bool hasSupport) => mode == Mode.Support && !hasSupport;

    // Unsynced where that is safe. Without it only NPCs or other players are left.
    internal static Mode FinalMode(Mode mode, TerritoryData.CfcData duty, int itemLevel, bool allowUnsync)
    {
        bool solo = allowUnsync && CanSoloUnsynced(duty.ContentType, duty.ClassJobLevelSync);
        return mode == Mode.Regular && !solo ? Mode.Support
            : mode == Mode.Support && solo && MeetsItemLevelGap(itemLevel, duty.RequiredItemLevel) ? Mode.Regular
            : mode;
    }

    // Only once the game would let the player queue.
    internal static bool GoesToPlayer(Mode mode, TerritoryData.CfcData duty, int level, int itemLevel, bool allowUnsync, bool hasSupport) =>
        level >= duty.RequiredLevel && itemLevel >= duty.RequiredItemLevel &&
        NeedsDutyFinder(FinalMode(mode, duty, itemLevel, allowUnsync), hasSupport);

    internal static bool StopsInList(bool listRun, bool enabled, bool hasSupport) => listRun && enabled && !hasSupport;

    internal const int MinLevelGap = 10;
    internal const int MaxLevelGap = 30;

    internal static bool MeetsLevelGap(int playerLevel, int syncLevel, int gap) =>
        playerLevel - Math.Clamp(gap, MinLevelGap, MaxLevelGap) >= syncLevel;

    // Many trials list no required item level (995).
    internal static bool MeetsItemLevelGap(int itemLevel, int requiredItemLevel) =>
        requiredItemLevel > 0 && itemLevel - 200 >= requiredItemLevel;

    // Too hard to solo at level 100.
    internal static bool CanSoloUnsynced(EContentType? type, int syncLevel) => type != EContentType.Trials || syncLevel < 90;

    internal sealed class Factory(AutoDutyProvider autoDuty, TerritoryData territoryData, Configuration configuration,
        StoryCatchUp storyCatchUp, QuestStopPolicy stopPolicy, Repair.Factory repair, ICondition condition, GroupDuty groupDuty) : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (step.InteractionType != EInteractionType.Duty)
                yield break;

            if (step.DutyOptions == null)
                throw new ArgumentException($"{nameof(step.DutyOptions)} is missing", nameof(step));

            bool variant = territoryData.TryGetCfc(step.DutyOptions.ContentFinderConditionId, out TerritoryData.CfcData? cfc) &&
                           cfc.ContentType == EContentType.Variant;
            if (!variant && StopsInList(stopPolicy.IsListRun, configuration.Characters.StopAtGroupDuties,
                    territoryData.HasDutySupport(step.DutyOptions.ContentFinderConditionId)))
            {
                yield return new GroupStopTask(step.DutyOptions.ContentFinderConditionId);
                yield break;
            }

            if (!autoDuty.CanRunDuty(step.DutyOptions))
            {
                if (variant)
                    yield return new OpenVariantDFTask(step.DutyOptions.ContentFinderConditionId);
                else if (!step.DutyOptions.LowPriority)
                    yield return new OpenDutyFinderTask(step.DutyOptions.ContentFinderConditionId);
                if (configuration.Duties.SetAsideManualDuties)
                    yield return new SetAsideTask(quest.Id, sequence.Sequence, step.DutyOptions.ContentFinderConditionId);
                yield break;
            }

            if (territoryData.TryGetCfc(step.DutyOptions.ContentFinderConditionId, out TerritoryData.CfcData? duty) &&
                StartAutoDutyExecutor.GetPlayerLevel() is { } level and > 0 && CatchUp(quest.Info, duty, level) is { } catchUp)
            {
                foreach (ITask task in catchUp)
                    yield return task;
                yield break;
            }

            bool allowUnsync = step.DutyOptions.CanUnsync is not false;
            Mode dutyMode = Mode.Support;
            if (allowUnsync && configuration.Duties.RunUnsynced && quest.Id is QuestId { Value: >= 357 and <= 360 })
                dutyMode = Mode.Regular;
            else if (variant)
                dutyMode = Mode.Variant;
            else if (allowUnsync && configuration.Duties.RunUnsynced)
            {
                unsafe
                {
                    PlayerState* playerState = PlayerState.Instance();
                    if (playerState != null && territoryData.TryGetCfc(step.DutyOptions.ContentFinderConditionId,
                                                                   out TerritoryData.CfcData? cfcData) &&
                            MeetsLevelGap(playerState->CurrentLevel, cfcData.ClassJobLevelSync,
                                configuration.Duties.UnsyncLevelGap))
                        dutyMode = Mode.Regular;
                }
            }

            uint cfcId = step.DutyOptions.ContentFinderConditionId;
            bool needsGroup = cfc != null &&
                GoesToPlayer(dutyMode, cfc, StartAutoDutyExecutor.GetPlayerLevel() ?? 0, storyCatchUp.ItemLevel() ?? 0,
                    allowUnsync && configuration.Duties.RunUnsynced, territoryData.HasDutySupport(cfcId));
            bool queues = needsGroup && groupDuty.MayQueue(cfcId);
            if (queues || needsGroup && configuration.Duties.SetAsideManualDuties)
            {
                if (!condition[ConditionFlag.InDutyQueue])
                {
                    foreach (ITask task in repair.BeforeDungeon())
                        yield return task;
                    yield return new EquipRecommended.EquipTask();
                }

                if (queues)
                {
                    yield return new StartAutoDutyTask(cfcId, Mode.Players, AllowUnsync: false, step.DutyOptions.Enabled);
                    if (!QuestWorkUtils.HasCompletionFlags(step.CompletionQuestVariablesFlags))
                        yield return new WaitAtEnd.StepOrSequence();
                    yield break;
                }

                yield return new OpenDutyFinderTask(cfcId);
                yield return new SetAsideTask(quest.Id, sequence.Sequence, cfcId, NeedsGroup: true);
                yield break;
            }

            // Each defeat wears the gear down, and a duty that is tried again has no quest to accept before it.
            if (!condition.Any(ConditionFlag.InDutyQueue, ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95))
                foreach (ITask task in repair.BeforeDungeon())
                    yield return task;

            yield return new StartAutoDutyTask(step.DutyOptions.ContentFinderConditionId, dutyMode, allowUnsync,
                step.DutyOptions.Enabled, quest.Info.IsMainScenarioQuest || configuration.Duties.LootOutsideMainScenario);

            if (!QuestWorkUtils.HasCompletionFlags(step.CompletionQuestVariablesFlags))
                yield return new WaitAtEnd.StepOrSequence();
        }

        private List<ITask>? CatchUp(IQuestInfo quest, TerritoryData.CfcData duty, int level)
        {
            if (duty.RequiredLevel > level)
            {
                string reason = _LF("'{0}' needs level {1} (you're level {2})", duty.Name, duty.RequiredLevel, level);
                if (storyCatchUp.ClassQuestFirst(quest, reason) is { } classQuest)
                    return classQuest;

                // A plan levels for it once the duty is refused.
                if (quest.IsMainScenarioQuest)
                    stopPolicy.NeededLevel = duty.RequiredLevel;
                return storyCatchUp.Enabled && storyCatchUp.LevelRun(reason, level) is { } run ? [.. run, new StoryCatchUp.Replan()] : null;
            }

            if (stopPolicy.NeededLevel <= level)
                stopPolicy.NeededLevel = null;
            return storyCatchUp.ItemLevel() is { } itemLevel && duty.RequiredItemLevel > itemLevel
                ? storyCatchUp.GearUp(quest, duty, level, itemLevel, runs: storyCatchUp.Enabled || quest.IsMainScenarioQuest && PlanLevels)
                : null;
        }

        private bool PlanLevels => stopPolicy.HoldsEnd?.Invoke() == true &&
                                   configuration is { Plan.LevelForStory: true, Duties.RunInstancedContentWithAutoDuty: true };
    }

    internal sealed record StartAutoDutyTask
    (
        uint CfcId,
        Mode Mode,
        bool AllowUnsync = true,
        bool PathEnabled = true,
        bool Loot = true)
        : ITask
    {
        public override string ToString() => $"AutoDuty({CfcId}, {Mode})";
    }

    internal sealed class StartAutoDutyExecutor(
        GearStatsCalculator gearStatsCalculator,
        AutoDutyProvider autoDuty,
        TerritoryData territoryData,
        Configuration configuration,
        GameFunctions gameFunctions,
        ICondition condition,
        IChatGui? chatGui = null,
        GroupDuty? groupDuty = null,
        FailedDuties? failedDuties = null) : TaskExecutor<StartAutoDutyTask>, IStoppable
    {
        // Something short, such as a walk that is just ending.
        private static readonly TimeSpan RefusalLimit = TimeSpan.FromSeconds(30);
        private Guid? _operationId;
        private DateTime? _refusedSince;
        private bool _leftOut;

        public override ETaskResult Update()
        {
            if (_operationId == null)
            {
                if (HasToWait || IsRefused())
                    return ETaskResult.StillRunning;
                StartDuty();
            }

            var operation = autoDuty.Operation;
            if (_operationId == null || operation.Id != _operationId)
                throw new TaskException(_LE("AutoDuty is no longer running Questionable's duty."));
            if (operation.NeedsConfirmation || operation.IsAbandoned)
                throw new TaskException(operation.Text);
            if (!operation.IsFinished)
                return ETaskResult.StillRunning;

            bool completed = operation.Status == ExternalOperationStatus.Succeeded;
            bool entered = operation.EnteredDuty;
            LocalText message = operation.Text;
            operation.TryClearFinished(_operationId);
            if (Task.Mode == Mode.Support && completed)
                failedDuties?.Worked(Task.CfcId);
            if (!completed)
            {
                LeaveOut(entered);
                if (Task.Mode == Mode.Players && entered)
                    groupDuty?.Failed(Task.CfcId);
                else if (Task.Mode == Mode.Players)
                    groupDuty?.Refused(Task.CfcId);
                throw new TaskException(autoDuty.StopReason is { Length: > 0 } reason ? _LE("{0}: {1}", message, reason) : message);
            }

            return ETaskResult.TaskComplete;
        }

        // For whoever stops it because it gets nowhere.
        internal void LeaveOut()
        {
            if (IsRunning)
                LeaveOut(autoDuty.Operation.EnteredDuty);
        }

        private bool IsRunning => _operationId != null && autoDuty.Operation.Id == _operationId;

        private void LeaveOut(bool entered)
        {
            if (_leftOut || Task.Mode != Mode.Support || failedDuties == null)
                return;

            _leftOut = true;
            TimeSpan rest = failedDuties.Failed(Task.CfcId, DateTime.Now, entered);
            string name = territoryData?.GetCfc(Task.CfcId)?.Name ?? Task.CfcId.ToString(CultureInfo.InvariantCulture);
            chatGui?.Print(rest < FailedDuties.FirstRest
                    ? _LF("'{0}' didn't start, so it isn't picked for leveling for the next {1} minutes.", name, (int)rest.TotalMinutes)
                    : _LF("'{0}' didn't work, so it isn't picked for leveling for the next {1} hours.", name, (int)rest.TotalHours),
                CommandHandler.MessageTag, CommandHandler.TagColor);
        }

        public void StopNow()
        {
            if (!IsRunning)
                return;

            // It never got in, or nobody knows what became of it. The run is stopped for that before Update hears of it.
            if (autoDuty.Operation is { NeedsConfirmation: true, RunRequested: true, EnteredDuty: var entered })
                LeaveOut(entered);
            autoDuty.CancelRun();
        }

        public override bool ShouldInterruptOnDamage() => _operationId == null;

        public override bool WasInterrupted() => _operationId == null &&
            (condition[ConditionFlag.InCombat] || base.WasInterrupted());

        protected override bool Start()
        {
            _operationId = null;
            _refusedSince = null;
            _leftOut = false;
            if (!HasToWait && !IsRefused())
                StartDuty();
            return true;
        }

        private bool IsRefused()
        {
            if (Task.Mode != Mode.Players || autoDuty.FindProblem(Task.CfcId, Task.Mode) is not { } problem)
                return false;

            _refusedSince ??= DateTime.Now;
            if (DateTime.Now - _refusedSince < RefusalLimit)
                return true;

            // The next try leaves it to the player.
            groupDuty?.Refused(Task.CfcId);
            throw new TaskException(_LE("{0} can't queue for this duty: {1}", Brand.Duty, problem));
        }

        // The player queued for something else, which may take a while.
        private bool HasToWait => condition[ConditionFlag.InCombat] || condition[ConditionFlag.InDutyQueue];

        private void StartDuty()
        {
            if (!territoryData.TryGetCfc(Task.CfcId, out var cfcData))
                throw new TaskException(_LE("Failed to get territory ID for content finder condition"));

            // Otherwise AutoDuty keeps queueing and the duty finder keeps refusing.
            if (GetPlayerLevel() is { } playerLevel && playerLevel > 0 && cfcData.RequiredLevel > playerLevel)
                throw new NeedsPlayerException(_LE("Stopped: '{0}' needs level {1} (you're level {2}).",
                    cfcData.Name, cfcData.RequiredLevel, playerLevel));

            short currentItemLevel = GetItemLevel(gearStatsCalculator) ?? throw new TaskException(_LE("Equipped items unavailable"));
            if (cfcData.RequiredItemLevel > currentItemLevel)
                throw new NeedsPlayerException(
                    _LE("Could not use AutoDuty to queue for {0}, required item level: {1}, current item level: {2}.", cfcData.Name, cfcData.RequiredItemLevel, currentItemLevel));
            Mode dutyMode = FinalMode(Task.Mode, cfcData, currentItemLevel, Task.AllowUnsync && configuration.Duties.RunUnsynced);

            if (NeedsDutyFinder(dutyMode, territoryData.HasDutySupport(Task.CfcId)))
            {
                gameFunctions.OpenDutyFinder(Task.CfcId);
                throw new NeedsPlayerException(_LE("Stopped: '{0}' has no Duty Support. Queue for it in the Duty Finder, then start again.",
                    cfcData.Name));
            }

            Guid? previousId = autoDuty.Operation.Id;
            try
            {
                autoDuty.StartDuty(Task.CfcId, dutyMode, Task.PathEnabled, Task.Loot);
                // AutoDuty takes a while to queue, which looked like nothing was happening.
                chatGui?.Print(Task.Mode == Mode.Players
                        ? _LF("Queueing for '{0}' with other players, through {1}. That can take a while.", cfcData.Name, Brand.Duty)
                        : _LF("Starting '{0}' with AutoDuty. It can take a moment before anything moves.", cfcData.Name),
                    CommandHandler.MessageTag, CommandHandler.TagColor);
            }
            catch (TaskException)
            {
                // Something else that is still going on says nothing about the duty.
                if (Task.Mode == Mode.Support && !autoDuty.HasOperation && !autoDuty.MayBeMovingCharacter() &&
                    autoDuty.FindProblem(Task.CfcId, dutyMode) != null)
                    LeaveOut(entered: false);
                throw;
            }
            finally
            {
                // A lost Run reply can still have started work.
                if (previousId == null)
                    _operationId = autoDuty.Operation.Id;
            }
        }

        internal static unsafe short? GetPlayerLevel()
        {
            PlayerState* playerState = PlayerState.Instance();
            return playerState == null ? null : playerState->CurrentLevel;
        }

        internal static unsafe short? GetItemLevel(GearStatsCalculator gearStatsCalculator)
        {
            InventoryManager* inventoryManager = InventoryManager.Instance();
            if (inventoryManager == null)
                return null;
            InventoryContainer* equippedItems = inventoryManager->GetInventoryContainer(InventoryType.EquippedItems);
            return equippedItems == null ? null : gearStatsCalculator.CalculateAverageItemLevel(equippedItems);
        }
    }

    internal sealed record OpenDutyFinderTask(uint CfcId) : ITask
    {
        public override string ToString() => $"OpenDutyFinder({CfcId})";
    }

    internal sealed class OpenDutyFinderExecutor
    (
        GameFunctions gameFunctions,
        ICondition condition) : TaskExecutor<OpenDutyFinderTask>
    {
        protected override bool Start()
        {
            if (condition[ConditionFlag.InDutyQueue])
                return false;

            gameFunctions.OpenDutyFinder(Task.CfcId);
            return true;
        }

        public override ETaskResult Update() => ETaskResult.TaskComplete;

        public override bool ShouldInterruptOnDamage() => false;
    }

    internal sealed record OpenVariantDFTask(uint CfcId) : ITask
    {
        public override string ToString() => $"OpenVariantDF({CfcId})";
    }

    internal sealed class OpenVariantDFExecutor
    (
        GameFunctions gameFunctions,
        ICondition condition) : TaskExecutor<OpenVariantDFTask>
    {
        protected override bool Start()
        {
            if (condition[ConditionFlag.InDutyQueue])
                return false;

            gameFunctions.OpenVariantDF();
            return true;
        }

        public override ETaskResult Update() => ETaskResult.TaskComplete;

        public override bool ShouldInterruptOnDamage() => false;
    }

    internal sealed record GroupStopTask(uint CfcId) : ITask
    {
        public override string ToString() => $"GroupStop({CfcId})";
    }

    internal sealed class GroupStopExecutor(TerritoryData territoryData, IChatGui chatGui, ILogger<GroupStopExecutor> logger)
        : TaskExecutor<GroupStopTask>
    {
        protected override bool Start()
        {
            string duty = territoryData.GetCfc(Task.CfcId)?.Name ?? Task.CfcId.ToString(CultureInfo.InvariantCulture);
            logger.LogInformation("Stopping at {Duty}, it has no Duty Support", duty);
            chatGui.Print(_LF("Stopped at '{0}': it has no Duty Support, so the list moves on.", duty),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            return true;
        }

        public override ETaskResult Update() => ETaskResult.StillRunning;

        public override bool ShouldInterruptOnDamage() => false;
    }

    // NeedsGroup: AutoDuty could run it, but not alone or with NPCs.
    internal sealed record SetAsideTask(ElementId QuestId, byte Sequence, uint CfcId, bool NeedsGroup = false) : ITask
    {
        public override string ToString() => $"SetAside({QuestId}, {CfcId})";
    }

    internal sealed class SetAsideExecutor(TerritoryData territoryData, QuestController questController, IChatGui chatGui,
        GroupDuty groupDuty, RunLog runLog, PhoneAlert phoneAlert, NotificationMasterIpc notifications, ILogger<SetAsideExecutor> logger) : TaskExecutor<SetAsideTask>
    {
        protected override bool Start()
        {
            string duty = territoryData.GetCfc(Task.CfcId)?.Name ?? Task.CfcId.ToString(CultureInfo.InvariantCulture);
            // A single-quest run would move on to another journal quest and stop as "Finished", hiding why.
            if (questController.AutomationType is QuestController.EAutomationType.SingleQuestA or QuestController.EAutomationType.SingleQuestB)
                throw new NeedsPlayerException(Task.NeedsGroup
                    ? _LE("Stopped: '{0}' has no Duty Support. Queue for it in the Duty Finder, then start again.", duty)
                    : _LE("AutoDuty is disabled or this duty is excluded or unsupported."));

            SetAsideQuests.Add(Task.QuestId, Task.Sequence);
            groupDuty.Add(Task.QuestId, Task.Sequence, Task.CfcId);
            logger.LogInformation("Setting {QuestId} aside, it waits on {Duty}", Task.QuestId, duty);
            chatGui.Print(Task.NeedsGroup
                    ? _LF("'{0}' can't be done with NPCs. Your gear is ready: join it in the Duty Finder whenever you like, and play it yourself. Questionable does other quests until then, waits while you play, and goes on with the story after it.", duty)
                    : _LF("Setting this quest aside: run '{0}' yourself. Questionable carries on with other quests and comes back once it's done.", duty),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            string text = _LF("A quest needs you: run '{0}' yourself.", duty);
            runLog.Add(ERunEvent.Waiting, text);
            // The same text only goes to the phone once.
            _ = phoneAlert.Send(text);
            notifications.Notify(text);
            return true;
        }

        public override ETaskResult Update() => ETaskResult.StillRunning;

        public override bool ShouldInterruptOnDamage() => false;
    }
}
