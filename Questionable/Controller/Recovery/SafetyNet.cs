using ECommons.ExcelServices;
using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Event;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Client.UI.Misc;
using Questionable.Controller.GameUi;
using Questionable.Controller.Steps.Common;
using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;
using Questionable.Windows.ConfigComponents;
using EAutomationType = Questionable.Controller.QuestController.EAutomationType;

namespace Questionable.Controller.Recovery;

// Ends the situations in which everything else waits: dead with no run to notice it, attacked while nothing fights,
// a window nobody answers, and a quest that goes in circles.
[RegisterSingleton]
internal sealed class SafetyNet : IDisposable
{
    internal static readonly TimeSpan AttackLimit = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan BattleLimit = TimeSpan.FromMinutes(3);
    // Tireless Duty waits up to five minutes for the map of a new dungeon.
    private static readonly TimeSpan DungeonLimit = TimeSpan.FromMinutes(6);
    // A boss can be fought from one spot, but not for this long.
    private static readonly TimeSpan BossLimit = TimeSpan.FromMinutes(15);
    private static readonly TimeSpan PluginWait = TimeSpan.FromSeconds(45);
    internal static readonly TimeSpan TellAfter = TimeSpan.FromMinutes(8);
    internal static readonly TimeSpan LeaveAfter = TimeSpan.FromMinutes(2);
    // Somebody may be in there on purpose.
    internal static readonly TimeSpan LeaveOwnAfter = TimeSpan.FromMinutes(10);
    internal static readonly TimeSpan AnswerAfter = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan CloseAfter = TimeSpan.FromSeconds(150);
    internal static readonly TimeSpan CallAfter = TimeSpan.FromMinutes(6);
    internal static readonly TimeSpan ProgressLimit = TimeSpan.FromMinutes(40);
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan FightEvery = TimeSpan.FromSeconds(30);
    private static readonly TimeSpan GuardAfter = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan EscapeEvery = TimeSpan.FromMinutes(1);

    private readonly QuestController _questController;
    private readonly RunKeeper _runKeeper;
    private readonly PluginConfigComponent _plugins;
    private readonly Planner _planner;
    private readonly InteractionUiController _dialogues;
    private readonly GameFunctions _gameFunctions;
    private readonly PhoneAlert _phoneAlert;
    private readonly RunLog _runLog;
    private readonly Configuration _configuration;
    private readonly IClientState _clientState;
    private readonly IObjectTable _objectTable;
    private readonly ICondition _condition;
    private readonly IFramework _framework;
    private readonly ILogger<SafetyNet> _logger;

    private readonly ZoneEntry _zoneEntry;
    private readonly BossModIpc _bossMod;
    private readonly ITargetManager _targetManager;
    private readonly AutoDutyProvider _autoDuty;
    private readonly GroupDuty _groupDuty;
    private readonly IdleWatch _dungeon = new();
    private readonly IdleWatch _battle = new();
    private bool _battleRestarted;
    private readonly PurchaseState _purchase;
    private readonly Timer _blocked = new();
    private bool _told;
    private readonly Timer _missing = new();
    private readonly Timer _attacked = new();
    private readonly Timer _alone = new();
    private readonly AwayWatch _away = new();
    private (ulong Id, uint Health) _target;
    private bool _guards;
    private readonly IdleWatch _inDuty = new();
    private bool _enteredDuty;
    private readonly Timer _occupied = new();
    private readonly Timer _progress = new();
    private DateTime _nextCheck;
    private DateTime _nextFight;
    private DateTime _nextEscape;
    private DateTime _nextClose;
    private bool _answered;
    private bool _called;
    private (ElementId Quest, byte Sequence)? _at;

    public SafetyNet(QuestController questController, RunKeeper runKeeper, Planner planner, InteractionUiController dialogues, PluginConfigComponent plugins,
        GameFunctions gameFunctions, BossModIpc bossMod, AutoDutyProvider autoDuty, GroupDuty groupDuty, PhoneAlert phoneAlert, RunLog runLog, Configuration configuration, IClientState clientState,
        IObjectTable objectTable, ICondition condition, IFramework framework, ZoneEntry zoneEntry, ITargetManager targetManager, PurchaseState purchase, ILogger<SafetyNet> logger)
    {
        _questController = questController;
        _runKeeper = runKeeper;
        _plugins = plugins;
        _planner = planner;
        _dialogues = dialogues;
        _gameFunctions = gameFunctions;
        _bossMod = bossMod;
        _autoDuty = autoDuty;
        _groupDuty = groupDuty;
        _phoneAlert = phoneAlert;
        _runLog = runLog;
        _configuration = configuration;
        _clientState = clientState;
        _objectTable = objectTable;
        _condition = condition;
        _framework = framework;
        _zoneEntry = zoneEntry;
        _targetManager = targetManager;
        _purchase = purchase;
        _logger = logger;
        _runKeeper.MissingPlugins = plugins.LostPlugins;
        _framework.Update += Update;
    }

    // Since when something has been going on without a break.
    internal sealed class Timer
    {
        private DateTime? _since;

        public TimeSpan Update(bool active, DateTime now)
        {
            if (!active)
            {
                _since = null;
                return TimeSpan.Zero;
            }

            _since ??= now;
            return now - _since.Value;
        }
    }

    public void Dispose()
    {
        _framework.Update -= Update;
        _runKeeper.MissingPlugins = null;
    }

    // The player isn't expected to do anything.
    private bool IsInCharge => _runKeeper.IsLookedAfter || IsBetweenRuns || _planner.IsRunning;

    private bool IsBetweenRuns => !_questController.IsRunning && (_runKeeper.IsWaiting || _planner.IsRunning);

    private bool IsInDuty => _condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95);

    private void Update(IFramework framework)
    {
        DateTime now = DateTime.Now;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        _plugins.NoteLoaded(anew: !IsInCharge);
        GuardPlayer(now);
        if (_configuration.Recovery is { Enabled: true, KeepAwake: true } && _clientState.IsLoggedIn &&
            (IsInCharge || _configuration.Plan.StartDaily || _questController.AutomationType != EAutomationType.Manual))
            StayAwake();

        if (!_configuration.Recovery.Enabled || !_clientState.IsLoggedIn || _objectTable[0] == null || !IsInCharge ||
            // Leaving it, or going home when defeated, is up to the player.
            _questController.SimulatedQuest != null || _groupDuty.Holds)
        {
            _attacked.Update(active: false, now);
            _blocked.Update(active: false, now);
            _missing.Update(active: false, now);
            _inDuty.Reset();
            _occupied.Update(active: false, now);
            _progress.Update(active: false, now);
            return;
        }

        TellBlocker(now);
        if (_condition[ConditionFlag.Unconscious])
        {
            // A run that is going does this itself.
            if (IsBetweenRuns && !_questController.IsRecovering)
                _questController.ConfirmReturn();
            return;
        }

        WatchPlugins(now);
        WatchDuty();
        WatchDungeon();
        WatchBattle();
        WatchFight(now);
        WatchWindows(now);
        WatchProgress(now);
    }

    // Waiting for a FATE, a craft or the next reset looks to the game like nobody is there, and it logs the character out.
    private unsafe void StayAwake()
    {
        InputTimerModule* timers = InputTimerModule.Instance();
        if (timers == null)
            return;

        _away.SetBack();

        timers->AfkTimer = 0;
        timers->ContentInputTimer = 0;
        timers->InputTimer = 0;
    }

    // Nothing is running, and the player went away without a safe place to stand.
    private unsafe void GuardPlayer(DateTime now)
    {
        InputTimerModule* timers = InputTimerModule.Instance();
        if (!_clientState.IsLoggedIn || timers == null || _objectTable[0] is not IPlayerCharacter player)
            return;

        if (_guards)
        {
            _guards = _questController.IsRunning;
            // Somebody pressed Stop in the middle of the fight.
            if (!_guards && _condition[ConditionFlag.InCombat])
                _away.Returned();
            else
                _away.Fought(now);
        }

        (ulong Id, uint Health) target = _targetManager.Target is IBattleNpc enemy ? (enemy.GameObjectId, enemy.CurrentHp) : default;
        bool acting = player.IsCasting || target.Id == _target.Id && target.Health < _target.Health;
        _target = target;
        bool away = _away.Update(timers->InputTimer, player.Position, acting, now);

        bool alone = away && _configuration.Recovery.GuardWhileAway && !_questController.IsRunning && !IsInCharge &&
                     _questController.AutomationType == EAutomationType.Manual && !_questController.IsRecovering && !_questController.HasExternalOperation &&
                     _condition[ConditionFlag.InCombat] && !_condition[ConditionFlag.Unconscious] && !IsInDuty && !_clientState.IsPvP &&
                     !CantFight && !_questController.LeavesFight && !_gameFunctions.IsOccupied();
        if (_alone.Update(alone, now) < GuardAfter)
            return;

        _alone.Update(active: false, now);
        if (!FightBack())
            return;

        _guards = true;
        _logger.LogInformation("Attacked while the player is away, fighting back");
        _runLog.Add(ERunEvent.Resumed, _L("Something attacked you while you were away, fighting back"));
    }

    private bool FightBack()
    {
        List<ITask> tasks = _condition[ConditionFlag.Mounted] ? [new MountStep.UnmountTask()] : [];
        tasks.Add(Combat.Factory.CreateTask(elementId: null, -1, isLastStep: false, EEnemySpawnType.FinishCombatIfAny, [], [], [], combatItemUse: null));
        return _questController.TryRunPlanTasks(tasks);
    }

    // Usually it goes away by itself. If not, the player should know why nothing happens.
    private void TellBlocker(DateTime now)
    {
        string? blocker = IsBetweenRuns ? _runKeeper.Blocker : null;
        if (_blocked.Update(blocker != null, now) < TellAfter)
        {
            _told = false;
            return;
        }

        if (_told)
            return;

        _told = true;
        string text = _LF("Can't carry on yet: {0}. It keeps trying.", blocker!.TrimEnd('.'));
        _runLog.Add(ERunEvent.Waiting, text);
        _ = _phoneAlert.Send(text);
    }

    // A plugin that updates itself is back within seconds. Without one that stays away, every quest would fail in turn.
    private void WatchPlugins(DateTime now)
    {
        string missing = _runKeeper.MissingPlugins?.Invoke() ?? string.Empty;
        bool gone = missing.Length > 0 && _questController.IsRunning && !_condition[ConditionFlag.InCombat] && !IsInDuty;
        if (_missing.Update(gone, now) < PluginWait)
            return;

        _missing.Update(active: false, now);
        _runLog.Add(ERunEvent.Problem, _LF("{0} is no longer loaded, waiting for it", missing));
        _questController.Stop("Required plugin missing");
    }

    // AutoDuty stopped inside, and nothing goes on until the duty's time is up.
    private void WatchDuty()
    {
        _enteredDuty = IsInDuty && (_enteredDuty || RunsDungeon ||
                                    _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask is QuestBattle.WaitForExit);
        // AutoDuty's work only counts as finished outside, so waiting for that in here would never end.
        bool nobody = !_questController.HasExternalOperation || !_autoDuty.MayBeMovingCharacter();
        bool left = (IsBetweenRuns || RunsDungeon || WaitsToTravel) && IsInDuty && nobody && !_condition[ConditionFlag.InCombat] && !IsBusyInDuty;
        if (!_inDuty.Update(task: null, _objectTable[0]!.Position, !left, LeaveLimit(_enteredDuty)))
            return;

        _runLog.Add(ERunEvent.Retry, _L("Left a duty that nothing was running any more"));
        EventFramework.LeaveCurrentContent(forced: false);
    }

    internal static TimeSpan LeaveLimit(bool entered) => entered ? LeaveAfter : LeaveOwnAfter;

    // The quest went on before its battle ended, and there is no way out of a duty.
    private bool WaitsToTravel => _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask is Steps.Movement.Travel.Task { TerritoryId: > 0 } travel &&
                                  travel.TerritoryId != _clientState.TerritoryType;

    private bool RunsDungeon => _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask is Duty.StartAutoDutyTask;

    private bool IsBusyInDuty => _gameFunctions.IsOccupied() ||
                                 _condition.Any(ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78);

    // AutoDuty can get stuck on the way, and the duty itself lasts another hour or more.
    private void WatchDungeon()
    {
        ITaskExecutor? executor = _questController.TaskQueue.CurrentTaskExecutor;
        ITask? task = executor?.CurrentTask;
        // Waiting for the others is part of it.
        bool busy = !RunsDungeon || !IsInDuty || IsBusyInDuty || task is Duty.StartAutoDutyTask { Mode: Duty.Mode.Players };
        if (!_dungeon.Update(task, _objectTable[0]!.Position, busy, _condition[ConditionFlag.InCombat] ? BossLimit : DungeonLimit))
            return;

        _runLog.Add(ERunEvent.Retry, _L("AutoDuty stood still in the duty, leaving it to try again"));
        // Otherwise the same one is picked again right away.
        (executor as Duty.StartAutoDutyExecutor)?.LeaveOut();
        _questController.Stop("Duty stood still");
    }

    // Boss Mod can stand still in a quest battle, for example when it has no plan for a part of it.
    private void WatchBattle()
    {
        ITask? task = _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask;
        bool busy = task is not QuestBattle.WaitForExit || !IsInDuty || _condition[ConditionFlag.InCombat] || IsBusyInDuty;
        if (task is not QuestBattle.WaitForExit)
            _battleRestarted = false;
        if (!_battle.Update(task, _objectTable[0]!.Position, busy, BattleLimit))
            return;

        if (_battleRestarted)
        {
            _battleRestarted = false;
            _runLog.Add(ERunEvent.Retry, _L("Nothing happened in the quest battle, leaving it to try again"));
            EventFramework.LeaveCurrentContent(forced: false);
            return;
        }

        _battleRestarted = true;
        _runLog.Add(ERunEvent.Retry, _L("Nothing happened in the quest battle, starting Boss Mod again"));
        try
        {
            _bossMod.StopQuestBattle();
            _bossMod.StartQuestBattle();
        }
        catch (TaskException e)
        {
            _logger.LogWarning(e, "Couldn't start Boss Mod again");
        }
    }

    private void WatchFight(DateTime now)
    {
        LeaveFight(now);
        bool helpless = _condition[ConditionFlag.InCombat] && !IsInDuty && !_questController.HasExternalOperation && !CantFight && !_questController.LeavesFight &&
                        !_gameFunctions.IsOccupied() && (IsBetweenRuns || IsIdleTask(_questController.TaskQueue.CurrentTaskExecutor?.CurrentTask));
        if (_attacked.Update(helpless, now) < AttackLimit || now < _nextFight)
            return;

        _nextFight = now + FightEvery;
        _logger.LogInformation("Attacked while nothing fights, fighting back");
        if (!IsBetweenRuns)
        {
            _questController.InterruptQueueWithCombat();
            return;
        }

        FightBack();
    }

    // Nothing else walks away from a fight that can't be won while the run waits.
    private void LeaveFight(DateTime now)
    {
        if (!IsBetweenRuns || !_condition[ConditionFlag.InCombat] || IsInDuty || !_questController.LeavesFight || now < _nextEscape ||
            _gameFunctions.IsOccupied() || _zoneEntry.TravelTo(_clientState.TerritoryType) is not { } away)
            return;

        _nextEscape = now + EscapeEvery;
        if (!_questController.TryRunPlanTasks([away]))
            return;

        _logger.LogInformation("Can't win this fight, going to the aetheryte");
        _runLog.Add(ERunEvent.Retry, _L("Left a fight that couldn't be won"));
    }

    // Tasks that only wait, or that the game refuses during a fight.
    internal static bool IsIdleTask(ITask? task) =>
        task == null || task is WaitCondition.Task or SwitchClassJob.Task or StepRetry.Task || task.GetType().DeclaringType == typeof(WaitAtEnd);

    private bool CantFight => _objectTable[0] is not IPlayerCharacter player || CombatController.CantFight((Job)player.ClassJob.RowId);

    // The open window keeps every task from going on, so nothing else notices it.
    private void WatchWindows(DateTime now)
    {
        // A shop that Knightshopper left open would keep its cancelled purchase from ever being cleared.
        bool leftOpen = _purchase.IsAbandoned || _purchase.NeedsConfirmation;
        bool occupied = _gameFunctions.IsOccupied() && (_questController.CanAnswerDialogue || leftOpen) && !_questController.IsWaitingOnPlayer && !IsInDuty &&
                        !_gameFunctions.IsLoadingScreenVisible() && !_condition.Any(ConditionFlag.OccupiedInCutSceneEvent,
                            ConditionFlag.WatchingCutscene, ConditionFlag.WatchingCutscene78, ConditionFlag.BetweenAreas,
                            ConditionFlag.BetweenAreas51, ConditionFlag.Crafting, ConditionFlag.Gathering, ConditionFlag.Fishing);
        TimeSpan time = _occupied.Update(occupied, now);
        if (time < AnswerAfter)
        {
            _answered = _called = false;
            return;
        }

        if (!_answered)
        {
            _answered = true;
            _dialogues.CheckOpenDialogues();
            return;
        }

        if (time < CloseAfter || now < _nextClose)
            return;

        _nextClose = now + TimeSpan.FromSeconds(30);
        if (OpenMenus.CloseAll() is { Count: > 0 } closed)
            _runLog.Add(ERunEvent.Retry, DialogueChoiceHandler.LastUnansweredPrompt is { } prompt
                ? _LF("Closed a window nobody answered ({0}): {1}", string.Join(", ", closed), prompt)
                : _LF("Closed a window nobody answered ({0})", string.Join(", ", closed)));

        if (time < CallAfter || _called)
            return;

        _called = true;
        string text = _L("Something on the screen keeps your character busy, and closing it didn't work. Have a look.");
        _runLog.Add(ERunEvent.Waiting, text);
        _ = _phoneAlert.Send(text);
    }

    // Steps that are done again and again look busy to everything else.
    private void WatchProgress(DateTime now)
    {
        (ElementId, byte)? at = _questController.CurrentQuest is { } current ? (current.Quest.Id, current.Sequence) : null;
        bool stuck = at != null && at == _at && _questController.AutomationType == EAutomationType.Automatic && !IsInDuty &&
                     !_questController.HasExternalOperation && !_questController.IsWaitingOnPlayer &&
                     !_condition.Any(ConditionFlag.Crafting, ConditionFlag.Gathering, ConditionFlag.Fishing);
        _at = at;
        if (_progress.Update(stuck, now) < ProgressLimit)
            return;

        _progress.Update(active: false, now);
        _questController.Stop("No progress");
    }
}
