using Dalamud.Utility;
using Questionable.Controller.Operations;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Shared;
using EAutomationType = Questionable.Controller.QuestController.EAutomationType;

namespace Questionable.Controller.Recovery;

// Starts a run again after a problem stopped it, so it's still going in the morning.
[RegisterSingleton]
internal sealed class RunKeeper : IDisposable
{
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(4);
    private static readonly TimeSpan FightLimit = TimeSpan.FromMinutes(10);
    private static readonly TimeSpan BehindLimit = TimeSpan.FromSeconds(8);
    private static readonly TimeSpan[] SingleWaits = [TimeSpan.FromSeconds(15), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(3)];
    private static readonly TimeSpan ConfirmAfter = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan BattleWait = TimeSpan.FromSeconds(2);
    internal const int MaxBattleTries = 5;
    private const string LoggedOut = "Logged out";
    private const string TaskEnd = "Task end";
    private const string BattleLost = "Battle lost";
    private const string DutyStop = "Making room for your duty";
    private static readonly TimeSpan AfterDuty = TimeSpan.FromSeconds(10);
    private static readonly HashSet<string> PlayerStops =
    [
        LoggedOut, "Other party members present", "Stop simulation during external operation", "Reload during external operation",
        "Step change during external operation", "Skip during external operation", "Sim move during external operation",
    ];
    // No path or too many deaths: the next try ends the same way.
    private static readonly HashSet<string> HopelessStops =
        ["Unknown sequence", "Unknown step", "Died too many times", "Turn-in blocked", "Delivery item missing", "Aether currents missing", "Currency over cap", TaskEnd];

    private readonly QuestController _questController;
    private readonly QuestStarter _questStarter;
    private readonly QuestStopPolicy _stopPolicy;
    private readonly OperationCoordinator _operations;
    private readonly MovementController _movement;
    private readonly MappingTheRealmIpc _mappingTheRealm;
    private readonly Configuration _configuration;
    private readonly QuestRegistry _questRegistry;
    private readonly GameFunctions _gameFunctions;
    private readonly IClientState _clientState;
    private readonly IObjectTable _objectTable;
    private readonly ICondition _condition;
    private readonly IFramework _framework;
    private readonly IChatGui _chatGui;
    private readonly RunLog _runLog;
    private readonly TrackRecord _trackRecord;
    private readonly TerritoryData _territoryData;
    private readonly GroupDuty _groupDuty;
    private readonly FailedDuties _failedDuties;
    private readonly ILogger<RunKeeper> _logger;
    private readonly KeepPolicy _policy = new();
    private readonly IdleWatch _idle = new();
    private readonly IdleWatch _behind = new();

    private DateTime? _resumeAt;
    private bool _releaseSkipped;
    private bool _awaitsDuty;
    private bool _resuming;
    private DateTime? _idleSince;
    private DateTime? _manualSince;
    private Vector3 _manualAt;
    private bool _nudged;
    private bool _stoppedAgain;
    private RunStop? _single;
    private (ElementId Quest, bool Redo)? _next;
    private Func<Quest?>? _singleChain;
    private int _singleTries;
    private int _battleTries;

    public RunKeeper(QuestController questController, QuestStarter questStarter, QuestStopPolicy stopPolicy,
        OperationCoordinator operations, MovementController movement, MappingTheRealmIpc mappingTheRealm, Configuration configuration,
        QuestRegistry questRegistry, GameFunctions gameFunctions, IClientState clientState, IObjectTable objectTable,
        ICondition condition, IFramework framework, IChatGui chatGui, RunLog runLog, TrackRecord trackRecord, TerritoryData territoryData, GroupDuty groupDuty, FailedDuties failedDuties, ILogger<RunKeeper> logger)
    {
        _questController = questController;
        _questStarter = questStarter;
        _stopPolicy = stopPolicy;
        _operations = operations;
        _movement = movement;
        _mappingTheRealm = mappingTheRealm;
        _configuration = configuration;
        _questRegistry = questRegistry;
        _gameFunctions = gameFunctions;
        _clientState = clientState;
        _objectTable = objectTable;
        _condition = condition;
        _framework = framework;
        _chatGui = chatGui;
        _runLog = runLog;
        _trackRecord = trackRecord;
        _territoryData = territoryData;
        _groupDuty = groupDuty;
        _failedDuties = failedDuties;
        _logger = logger;

        _runLog.Place = Here;
        _stopPolicy.WaitsForDuty = () => _configuration.Recovery.Enabled && DutyToWaitFor != null;
        _questController.KeepsGoing = OnStop;
        _questController.WaitsToGoOn = () => IsWaiting;
        _questController.StopWaiting += Cancel;
        _questController.AutomationTypeChanged += OnAutomationChanged;
        _framework.Update += Update;
    }

    // While a plan runs, it moves on to its next goal instead of waiting for a skipped quest.
    internal Func<bool>? HasOtherWork { get; set; }

    // A goal of a plan starts many runs.
    internal Func<bool>? InPlan { get; set; }

    // After a disconnect, while something is trying to log in again.
    internal Func<bool>? WaitsForLogin { get; set; }

    internal Action<Quest, RunStop>? StepFailed { get; set; }

    // Names of the plugins a run can't do without that aren't loaded. Empty: all there.
    internal Func<string>? MissingPlugins { get; set; }

    private string Missing => MissingPlugins?.Invoke() ?? string.Empty;

    // A run that is started again after a problem.
    internal bool IsLookedAfter => _questController.AutomationType == EAutomationType.Automatic ||
                                   _questController.AutomationType != EAutomationType.Manual && _questStarter.IsOwnRun;

    public bool IsWaiting => _resumeAt != null;

    // Nothing else is left to do until the player has run a duty.
    internal bool AwaitsDuty => IsWaiting && _awaitsDuty;

    // A plan or a character list has something else to do.
    private string? DutyToWaitFor =>
        !_stopPolicy.IsListRun && HasOtherWork?.Invoke() != true ? _groupDuty.Waiting : null;

    // Time to let go of the character, because the player runs a duty. Not in the middle of a talk or a fight.
    internal bool MakesRoom => _groupDuty.IsPlaying ||
                               _groupDuty.IsCalled && !_condition[ConditionFlag.InCombat] && !_gameFunctions.IsOccupied();

    public string? Status
    {
        get
        {
            if (_resumeAt is not { } at)
                return null;

            if (_groupDuty.Holds)
                return _L("Waiting while you run your duty");
            if (_awaitsDuty && !_releaseSkipped)
                return _LF("Waiting for you to run '{0}'", _groupDuty.Waiting ?? "?");

            int seconds = (int)Math.Ceiling((at - DateTime.Now).TotalSeconds);
            string when = seconds > 90 ? _LF("{0} min", (seconds + 59) / 60) : _LF("{0} s", Math.Max(0, seconds));
            return _releaseSkipped
                ? _LF("Only skipped quests are left, trying them again in {0}", when)
                : _LF("Hit a problem, carrying on in {0}", when);
        }
    }

    public void Dispose()
    {
        _framework.Update -= Update;
        _questController.AutomationTypeChanged -= OnAutomationChanged;
        _questController.KeepsGoing = null;
        _runLog.Place = null;
        _stopPolicy.WaitsForDuty = null;
        _questController.StopWaiting -= Cancel;
    }

    public void Cancel()
    {
        if (_resumeAt != null)
            End(_L("Stopped by you while waiting to carry on"));
    }

    private void End(string text)
    {
        _resumeAt = null;
        _single = null;
        _policy.Reset();
        _runLog.Add(ERunEvent.Stopped, text);
        // Ends a character list that was waiting on this run.
        _stopPolicy.Apply(QuestStopPolicy.UiStopReason, wasAutomatic: true);
    }

    internal void EndLoggedOut()
    {
        string text = _L("Logged out while waiting to carry on");
        _resumeAt = null;
        _single = null;
        _policy.Reset();
        _runLog.Add(ERunEvent.Stopped, text);
        _stopPolicy.ApplyLoggedOut(text);
        _questController.ForgetOnce();
    }

    internal static EStopCause CauseOf(string reason, bool finished, bool byPlayer, bool needsPlayer) =>
        byPlayer || PlayerStops.Contains(reason) || reason.StartsWith("Unsupported Area", StringComparison.Ordinal) ? EStopCause.Player
        : finished ? reason == QuestController.NoQuestReason ? EStopCause.NothingLeft : EStopCause.Finished
        : needsPlayer || HopelessStops.Contains(reason) ? EStopCause.Hopeless
        : EStopCause.Problem;

    private bool OnStop(RunStop stop)
    {
        _stoppedAgain = true;
        _awaitsDuty = false;
        _next = stop is { Finished: false, ByPlayer: false } ? stop.Next : null;
        if (stop is { Reason: TaskEnd, Detail: null })
            stop = stop with { Detail = _L("no plugin here can do this duty or battle, so it needs you") };
        if (stop is { Reason: BattleLost, Detail: null })
            stop = stop with { Detail = _L("the quest battle was lost too often") };
        if (stop.Reason == DutyStop)
            return GoesOnAfterDuty(stop);
        if (GoesOnInBattle(stop))
            return true;
        if (stop.Single)
            return OnSingleStop(stop);

        _single = null;
        Configuration.RecoveryConfiguration settings = _configuration.Recovery;
        EStopCause cause = CauseOf(stop.Reason, stop.Finished, stop.ByPlayer, stop.NeedsPlayer);
        if (stop is { Reason: LoggedOut, ByPlayer: false } && settings.Enabled && WaitsForLogin?.Invoke() == true)
        {
            WaitForLogin();
            return true;
        }

        // The quest isn't to blame, and may work once the plugin is back.
        if (cause == EStopCause.Hopeless && Missing.Length > 0)
            cause = EStopCause.Problem;

        cause = Judge(stop, cause);
        if (cause == EStopCause.Player || !settings.Enabled)
        {
            _resumeAt = null;
            _policy.Reset();
            NoteStop(stop, cause);
            return false;
        }

        string quest = stop.Quest is { } id ? NameOf(id) : _L("the run");
        string? duty = cause == EStopCause.NothingLeft ? DutyToWaitFor : null;
        TimeSpan giveUp = TimeSpan.FromHours(Math.Clamp(settings.GiveUpHours, 1, 24));
        EKeep keep = _policy.Decide(new(cause, stop.Quest, stop.Sequence), SetAsideQuests.Failed.Count > 0 || duty != null,
            settings.SkipFailingQuests, giveUp, out TimeSpan wait);
        if (keep == EKeep.WaitRound && HasOtherWork?.Invoke() == true)
            keep = EKeep.LeaveStopped;

        _releaseSkipped = false;
        switch (keep)
        {
            case EKeep.LeaveStopped:
                if (cause is EStopCause.Problem or EStopCause.Hopeless)
                    _runLog.Add(ERunEvent.Stopped, _LF("Gave up after {0} hours without progress. Last problem: {1}",
                        settings.GiveUpHours, stop.Detail ?? stop.Reason));
                else
                    _runLog.Add(ERunEvent.Done, _LF("Run ended: {0}", stop.Reason));
                _policy.Reset();
                return false;

            case EKeep.SetAside when stop.Quest is { } failing:
                SetAsideQuests.AddFailed(failing, stop.Sequence);
                _runLog.Add(ERunEvent.Skipped, _LF("Skipped {0} for now: {1}", quest, stop.Detail ?? stop.Reason));
                Say(_LF("Skipping '{0}' for now and going on with other quests. It gets another try later.", quest));
                break;

            // It goes on as soon as the duty is done.
            case EKeep.WaitRound when duty != null && SetAsideQuests.Failed.Count == 0:
                _awaitsDuty = true;
                wait = giveUp;
                string text = _LF("Nothing else to do until you've run '{0}'", duty);
                _runLog.Add(ERunEvent.Waiting, text);
                Say(text + ". " + _L("Questionable goes on by itself after it."));
                break;

            case EKeep.WaitRound:
                _awaitsDuty = duty != null;
                _releaseSkipped = true;
                _runLog.Add(ERunEvent.Waiting, _LF("Only skipped quests are left, trying them again in {0} min", (int)wait.TotalMinutes));
                break;

            default:
                _runLog.Add(ERunEvent.Problem, _LF("Stopped at {0}: {1}", quest, stop.Detail ?? stop.Reason));
                SayWaiting(stop, wait);
                break;
        }

        _resumeAt = DateTime.Now + wait;
        return true;
    }

    private bool GoesOnAfterDuty(RunStop stop)
    {
        _resumeAt = null;
        _releaseSkipped = false;
        _single = null;
        if (!_configuration.Recovery.Enabled || stop.Single && (!_questStarter.IsOwnRun || stop.Quest == null))
        {
            _runLog.Add(ERunEvent.Stopped, _L("Stopped, because you run a duty yourself"));
            return false;
        }

        _single = stop.Single ? stop : null;
        _singleChain = stop.Single ? _questController.NextInChain : null;
        _runLog.Add(ERunEvent.Waiting, _L("Waiting while you run your duty"));
        _resumeAt = DateTime.Now + AfterDuty;
        return true;
    }

    // Without a reason in the log, nobody can tell later why a run ended.
    private void NoteStop(RunStop stop, EStopCause cause)
    {
        if (cause == EStopCause.Finished || HasOtherWork?.Invoke() == true || _runLog.JustStopped)
            return;

        string? why = stop.Detail ?? (stop.ByPlayer ? null : stop.Reason);
        if (stop.ByPlayer)
            _runLog.Add(ERunEvent.Done, why == null ? _L("Stopped by you") : _LF("Stopped by you: {0}", why));
        else
            _runLog.Add(ERunEvent.Stopped, why!);
    }

    private bool IsInQuestBattle => _territoryData.IsQuestBattleInstance(_clientState.TerritoryType) && IsInDuty;

    private bool IsInDuty => _condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95);

    internal static bool KeepsBattle(EStopCause cause, int tries) =>
        cause is EStopCause.Problem or EStopCause.Hopeless && tries < MaxBattleTries;

    // Otherwise the character stands in the middle of the fight until it is lost.
    private bool GoesOnInBattle(RunStop stop)
    {
        if (!_configuration.Recovery.Enabled || !IsInQuestBattle || stop.Quest == null || stop.Single && !_questStarter.IsOwnRun ||
            !KeepsBattle(CauseOf(stop.Reason, stop.Finished, stop.ByPlayer, stop.NeedsPlayer), _battleTries))
            return false;

        _battleTries++;
        _releaseSkipped = false;
        _single = stop.Single ? stop : null;
        _singleChain = stop.Single ? _questController.NextInChain : null;
        _runLog.Add(ERunEvent.Retry, _LF("Stopped in the quest battle, going on with it: {0}", stop.Detail ?? stop.Reason));
        _resumeAt = DateTime.Now + BattleWait;
        return true;
    }

    // Notes what failed. A new route that did isn't worth more tries now.
    private EStopCause Judge(RunStop stop, EStopCause cause)
    {
        if (cause is not (EStopCause.Problem or EStopCause.Hopeless) || Missing.Length > 0 ||
            stop.Quest is not { } id || !_questRegistry.TryGetQuest(id, out Quest? quest))
            return cause;

        StepFailed?.Invoke(quest, stop);
        bool untried = _trackRecord.IsUntried(quest);
        _trackRecord.Note(quest, stop.Where == null ? stop.Detail ?? stop.Reason : $"{stop.Where}: {stop.Detail ?? stop.Reason}", DateTime.Now);
        if (!untried)
            return cause;

        _runLog.Add(ERunEvent.Problem, _LF("The new route of {0} doesn't work: {1}", quest.Info.Name, stop.Where ?? "?"));
        return EStopCause.Hopeless;
    }

    private void WaitForLogin()
    {
        _releaseSkipped = false;
        _runLog.Add(ERunEvent.Waiting, _L("Logged out, logging in again"));
        _resumeAt = DateTime.Now.AddSeconds(10);
    }

    // Null: leave it stopped. Tries: earlier ones at this part of the quest.
    internal static TimeSpan? SingleWait(EStopCause cause, int tries) =>
        cause == EStopCause.Problem && tries < SingleWaits.Length ? SingleWaits[tries] : null;

    private bool OnSingleStop(RunStop stop)
    {
        if (stop is { Reason: LoggedOut, ByPlayer: false, Quest: not null } && _configuration.Recovery.Enabled &&
            _questStarter.IsOwnRun && WaitsForLogin?.Invoke() == true)
        {
            _single = stop;
            _singleChain = _questController.NextInChain;
            WaitForLogin();
            return true;
        }

        EStopCause cause = CauseOf(stop.Reason, stop.Finished, stop.ByPlayer, stop.NeedsPlayer);
        if (cause == EStopCause.Hopeless && Missing.Length > 0)
            cause = EStopCause.Problem;

        cause = Judge(stop, cause);
        _singleTries = _single is { } last && last.Quest == stop.Quest && last.Sequence == stop.Sequence ? _singleTries : 0;
        _resumeAt = null;
        _releaseSkipped = false;
        if (!_configuration.Recovery.Enabled || !_questStarter.IsOwnRun || stop.Quest is not { } quest ||
            SingleWait(cause, _singleTries) is not { } wait)
        {
            _single = null;
            return false;
        }

        _singleTries++;
        _single = stop;
        _singleChain = _questController.NextInChain;
        _runLog.Add(ERunEvent.Problem, _LF("Stopped at {0}: {1}", NameOf(quest), stop.Detail ?? stop.Reason));
        SayWaiting(stop, wait);
        _resumeAt = DateTime.Now + wait;
        return true;
    }

    private void OnAutomationChanged(object? sender, AutomationEventArgs e)
    {
        _idle.Reset();
        _manualSince = null;
        _nudged = false;
        if (e.AutomationType == EAutomationType.Manual || _resuming)
            return;

        // Going from the pickup to the quest itself isn't a new run.
        if (_single is { } single && e.AutomationType != EAutomationType.Automatic && _questController.StartedQuest?.Quest.Id == single.Quest)
        {
            _resumeAt = null;
            return;
        }

        _resumeAt = null;
        _single = null;
        _next = null;
        _policy.Begin();
        // The player may have dealt with what made them fail.
        if (InPlan?.Invoke() != true && !_stopPolicy.IsListRun && !_questController.ContinuesRun)
        {
            SetAsideQuests.ReleaseFailed();
            _failedDuties.Clear();
        }

        if (e.AutomationType == EAutomationType.Automatic)
            _runLog.Add(ERunEvent.Started, _L("Run started"));
    }

    private void Update(IFramework framework)
    {
        if (_questController.AutomationType != EAutomationType.Manual && _questController.SimulatedQuest == null && MakesRoom)
        {
            _movement.Stop();
            _questController.Stop(DutyStop);
        }

        if (!_configuration.Recovery.Enabled)
        {
            _resumeAt = null;
            return;
        }

        if (!IsInDuty)
            _battleTries = 0;
        if (_questController.AutomationType == EAutomationType.Automatic)
        {
            if (_questController.CurrentQuest is { } quest && _questController.SimulatedQuest == null)
                _policy.Observe(quest.Quest.Id, quest.Sequence);
            WatchManualStep();
            WatchBehind();
            WatchIdle();
            return;
        }

        if (_questController.AutomationType != EAutomationType.Manual)
        {
            if (_questStarter.IsOwnRun)
            {
                WatchBehind();
                WatchIdle();
            }

            return;
        }

        if (_resumeAt is not { } at)
        {
            // Nobody presses the button for it, and the next start would be refused.
            if (_clientState.IsLoggedIn && !_questController.IsRunning)
                ConfirmPlugins();
            return;
        }

        // Logging in again hours later must not start anything.
        if (!_clientState.IsLoggedIn)
        {
            if (WaitsForLogin?.Invoke() != true)
                EndLoggedOut();
            return;
        }

        if (_groupDuty.Holds)
        {
            if (at < DateTime.Now + AfterDuty)
                _resumeAt = DateTime.Now + AfterDuty;
            return;
        }

        if (_awaitsDuty && (_groupDuty.Waiting == null || !SetAsideQuests.HasDuties))
        {
            _awaitsDuty = false;
            _resumeAt = at = DateTime.Now;
        }

        bool battle = _battleTries > 0 && IsInQuestBattle;
        if (battle)
            ConfirmBossMod();
        else
            ConfirmPlugins();
        if (DateTime.Now >= at && (battle ? CanResumeBattle : CanResume))
            Resume();
    }

    // The run is over for whoever started it, without being the player's stop.
    internal void Forget()
    {
        _resumeAt = null;
        _single = null;
        _policy.Reset();
    }

    // What keeps the run from going on, for the player to read.
    internal string? Blocker =>
        !_clientState.IsLoggedIn ? _L("not logged in")
        : Missing is { Length: > 0 } missing ? _LF("{0} isn't loaded", missing)
        : _questController.ExternalBlockReason ?? (
            !_mappingTheRealm.IsReady() ? _L("MappingTheRealm isn't ready")
            : _condition[ConditionFlag.Unconscious] ? _L("your character is defeated")
            : _condition[ConditionFlag.InCombat] ? _L("your character is in combat")
            : _condition.Any(ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95) ? _L("your character is in a duty")
            : _gameFunctions.IsOccupied() ? _L("something on the screen is open")
            : null);

    internal bool CanResume =>
        _clientState.IsLoggedIn && _objectTable[0] is { } && Missing.Length == 0 && !_groupDuty.Holds && _mappingTheRealm.IsReady() && !_questController.HasExternalOperation && !_questController.IsRunning &&
        !_gameFunctions.IsOccupied() && (!_condition[ConditionFlag.InCombat] || _questController.LeavesFight) && !_condition.Any(ConditionFlag.Unconscious,
            ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56,
            ConditionFlag.BoundByDuty95, ConditionFlag.Casting);

    private bool CanResumeBattle =>
        _objectTable[0] is { } && Missing.Length == 0 && _mappingTheRealm.IsReady() && !_questController.HasExternalOperation && !_questController.IsRunning &&
        !_gameFunctions.IsOccupied() && !_condition.Any(ConditionFlag.Unconscious, ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51);

    private void Resume()
    {
        _resumeAt = null;
        if (_releaseSkipped)
            SetAsideQuests.ReleaseFailed();
        _releaseSkipped = false;

        _logger.LogInformation("Starting the run again");
        _movement.Stop();
        _stoppedAgain = false;
        _resuming = true;
        try
        {
            _questController.ContinuesRun = true;
            if (_single is { } single)
                ResumeSingle(single);
            else
            {
                if (_next is { } next && _questController.NextQuest == null && _questRegistry.TryGetQuest(next.Quest, out Quest? quest) &&
                    !SetAsideQuests.All.ContainsKey(next.Quest))
                    _questController.SetNextQuest(quest, next.Redo);
                _questStarter.Start("Carry on");
            }
        }
        finally
        {
            _resuming = false;
        }

        if (_questController.AutomationType != EAutomationType.Manual)
        {
            _runLog.Add(ERunEvent.Resumed, _L("Carried on"));
            return;
        }

        // The next start may be the player's.
        _questController.ContinuesRun = false;
        if (!_stoppedAgain)
            // Something still blocks a start, such as a plugin that hasn't finished.
            _resumeAt = DateTime.Now.AddMinutes(1);
    }

    private void ResumeSingle(RunStop single)
    {
        if (!_questRegistry.TryGetQuest(single.Quest!, out Quest? quest))
            return;

        _questController.SetNextQuest(quest, single.Redo);
        if (_questStarter.StartSingleQuest("Carry on") && _singleChain != null)
            _questController.NextInChain = _singleChain;
    }

    // A lost reply from AutoDuty or Artisan otherwise waits for a click that nobody makes at night.
    internal void ConfirmPlugins()
    {
        if (!_configuration.Recovery.ConfirmIdlePlugins || !_questController.HasExternalOperation || !IsQuiet() ||
            _movement.IsPathRunning || _condition[ConditionFlag.InCombat])
        {
            _idleSince = null;
            return;
        }

        _idleSince ??= DateTime.Now;
        if (DateTime.Now - _idleSince < ConfirmAfter)
            return;

        foreach (IOperationProvider provider in _operations.Providers.Where(x => x.GetStatusView()?.Recovery?.CanConfirm == true).ToList())
            if (_questController.TryConfirmIdle(provider))
                _runLog.Add(ERunEvent.Retry, _LF("{0} is idle, so it no longer blocks the run", provider.Name));
    }

    // There is no quiet moment in a battle. This only works once none of its presets is on any more.
    private void ConfirmBossMod()
    {
        if (_configuration.Recovery.ConfirmIdlePlugins && EzThrottler.Throttle("RunKeeper.ConfirmBossMod", 1000))
            foreach (CombatCleanupProvider provider in _operations.Providers.OfType<CombatCleanupProvider>().Where(x => x.HasOperation).ToList())
                _questController.TryConfirmIdle(provider);
    }

    private bool IsQuiet() =>
        _clientState.IsLoggedIn && !_gameFunctions.IsOccupied() && !_mappingTheRealm.IsMeshBuilding() && !_condition.Any(
            ConditionFlag.BoundByDuty, ConditionFlag.BoundByDuty56, ConditionFlag.BoundByDuty95,
            ConditionFlag.InDutyQueue, ConditionFlag.WaitingForDuty, ConditionFlag.WaitingForDutyFinder, ConditionFlag.Crafting,
            ConditionFlag.ExecutingCraftingAction, ConditionFlag.PreparingToCraft, ConditionFlag.Gathering, ConditionFlag.Fishing,
            ConditionFlag.BetweenAreas, ConditionFlag.BetweenAreas51, ConditionFlag.Unconscious);

    private void WatchManualStep()
    {
        Configuration.RecoveryConfiguration settings = _configuration.Recovery;
        if (!settings.SkipManualSteps || !settings.SkipFailingQuests || !_questController.IsWaitingOnPlayer ||
            _questController.SimulatedQuest != null || _questController.CurrentQuest is not { } quest ||
            _objectTable[0]?.Position is not { } here || !IsQuiet() || _condition[ConditionFlag.InCombat] ||
            // Moving about means somebody is there and doing the step.
            _manualSince != null && Vector3.Distance(here, _manualAt) > IdleWatch.MoveThreshold)
        {
            _manualSince = null;
            return;
        }

        if (_manualSince == null)
        {
            _manualSince = DateTime.Now;
            _manualAt = here;
        }

        if (DateTime.Now - _manualSince < TimeSpan.FromMinutes(Math.Clamp(settings.ManualStepMinutes, 1, 120)))
            return;

        _manualSince = null;
        _questController.StopHelpless(_LF("this step needs you, and nobody did it in {0} min: {1}",
            settings.ManualStepMinutes, quest.FindStep()?.Comment ?? _L("do the step by hand")));
    }

    // After a fight the next part of the quest should start within a few seconds.
    private void WatchBehind()
    {
        bool busy = !_questController.IsBehind || !IsQuiet() || _condition[ConditionFlag.InCombat] || _objectTable[0] == null;
        if (!_behind.Update(_questController.StartedQuest, _objectTable[0]?.Position ?? Vector3.Zero, busy, BehindLimit))
            return;

        string at = _questController.DebugState is { Length: > 0 } state ? state : _questController.CurrentTaskName ?? "?";
        _runLog.Add(ERunEvent.Retry, _LF("The quest went on, but the run was still at the part before ({0}). Going on now.", at));
        _questController.CatchUp();
    }

    private void WatchIdle()
    {
        ITask? task = _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask;
        bool busy = _questController.HasExternalOperation || _questController.IsWaitingOnPlayer || !IsQuiet() ||
                    _questController.SimulatedQuest != null || _objectTable[0] == null || _questController.WaitsForMap ||
                    task is WaitAtEnd.WaitDelay or SocietyFate.Task;
        // A fight can stand still for a while.
        TimeSpan limit = _condition[ConditionFlag.InCombat] ? FightLimit : IdleLimit;
        if (!_idle.Update(task, _objectTable[0]?.Position ?? Vector3.Zero, busy, limit))
            return;

        string at = _questController.CurrentTaskName is { Length: > 0 } name ? name : _questController.DebugState ?? "?";
        // Without a quest there is no step to do again.
        if (!_nudged && _questController.CurrentQuest != null)
        {
            _nudged = true;
            _runLog.Add(ERunEvent.Retry, _LF("Nothing happened for {0} min ({1}), doing the step again", (int)limit.TotalMinutes, at));
            _movement.Stop();
            _mappingTheRealm.Stop();
            _questController.RedoFinishedSequence();
            _questController.ExecuteNextStep();
            return;
        }

        _nudged = false;
        _questController.StopStalled("Nothing happened", _LF("Nothing happened for {0} min ({1})", (int)limit.TotalMinutes, at));
    }

    private string? Here()
    {
        if (_objectTable[0] is not { } player || _clientState.TerritoryType == 0)
            return null;

        Vector3 spot = player.GetMapCoordinates();
        return string.Create(CultureInfo.CurrentCulture, $"{TerritoryData.GetNameAndId(_clientState.TerritoryType)}, {spot.X:0.0}, {spot.Y:0.0}");
    }

    private string NameOf(ElementId id) =>
        _questRegistry.TryGetQuest(id, out Quest? quest) ? quest.Info.Name : id.ToString();

    private void SayWaiting(RunStop stop, TimeSpan wait) => Say(_LF("Stopped at {0}: {1}",
            stop.Quest is { } id ? NameOf(id) : _L("the run"), (stop.Detail ?? stop.Reason).TrimEnd('.')) + ". " +
        _LF("Carrying on by itself in {0} s. Press Stop to end the run.", (int)wait.TotalSeconds));

    private void Say(string text) => _chatGui.Print(text, CommandHandler.MessageTag, CommandHandler.TagColor);
}
