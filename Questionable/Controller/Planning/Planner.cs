// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Shared;
using Entry = Questionable.Controller.Planning.PlanProgress.Entry;
using EAutomationType = Questionable.Controller.QuestController.EAutomationType;

namespace Questionable.Controller.Planning;

// Works through the goals of the plan one round at a time, and goes on with another goal when one can't be done.
[RegisterSingleton]
internal sealed class Planner : IDisposable
{
    private enum EPhase
    {
        Idle,
        Choosing,
        Tasks,
        Quests,
    }

    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SkippedQuestsWait = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan NoLevelingWait = TimeSpan.FromHours(1);
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(6);
    private static readonly TimeSpan FinishQuestTime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan LogoutLimit = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan RepairWait = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan RepeatWait = TimeSpan.FromMinutes(1);

    private readonly Dictionary<EGoal, IGoalRunner> _runners;
    private readonly JobLeveling _leveling;
    private readonly Repair.Factory _repair;
    private readonly ClassJobUtils _classJobUtils;
    private readonly QuestController _questController;
    private readonly QuestStopPolicy _stopPolicy;
    private readonly RunKeeper _runKeeper;
    private readonly RunLog _runLog;
    private readonly GameFunctions _gameFunctions;
    private readonly Configuration _configuration;
    private readonly IClientState _clientState;
    private readonly IObjectTable _objectTable;
    private readonly ICondition _condition;
    private readonly IFramework _framework;
    private readonly IChatGui _chatGui;
    private readonly ILogger<Planner> _logger;
    private readonly IdleWatch _idle = new();

    private EPhase _phase;
    private Entry? _entry;
    private GoalRound? _round;
    private bool _roundReached;
    private bool _levelingForStory;
    private int _storyLevel;
    private StopEventArgs? _stop;
    private DateTime _startedAt;
    private DateTime _lastUpdate;
    private DateTime _nextTry;
    private DateTime _nextRepair;
    private DateTime? _loggedOutSince;
    private string? _announced;

    public Planner(IEnumerable<IGoalRunner> runners, JobLeveling leveling, Repair.Factory repair, ClassJobUtils classJobUtils, QuestController questController,
        QuestStopPolicy stopPolicy, RunKeeper runKeeper, RunLog runLog, GameFunctions gameFunctions, Configuration configuration,
        IClientState clientState, IObjectTable objectTable, ICondition condition, IFramework framework, IChatGui chatGui, ILogger<Planner> logger)
    {
        _runners = runners.ToDictionary(x => x.Kind);
        _leveling = leveling;
        _repair = repair;
        _classJobUtils = classJobUtils;
        _questController = questController;
        _stopPolicy = stopPolicy;
        _runKeeper = runKeeper;
        _runLog = runLog;
        _gameFunctions = gameFunctions;
        _configuration = configuration;
        _clientState = clientState;
        _objectTable = objectTable;
        _condition = condition;
        _framework = framework;
        _chatGui = chatGui;
        _logger = logger;

        _questController.Stopped += OnStopped;
        _questController.QuestCompleted += OnQuestCompleted;
        _questController.StopWaiting += Cancel;
        _runKeeper.HasOtherWork = () => IsQuestRun && Progress?.HasOther(_entry!, DateTime.Now) == true;
        _stopPolicy.HoldsEnd = () => IsRunning;
        _framework.Update += Update;
    }

    public bool IsRunning => _phase != EPhase.Idle;
    public PlanProgress? Progress { get; private set; }
    public IEnumerable<EGoal> Kinds => _runners.Keys.Order();
    public Entry? Current => IsRunning ? _entry : null;
    private bool IsQuestRun => _phase == EPhase.Quests && _entry != null;

    public string? Status
    {
        get
        {
            if (!IsRunning)
                return null;
            if (_phase != EPhase.Choosing && _entry != null && _round != null)
                return _LF("Plan: {0}", _levelingForStory ? _LF("leveling to {0} for the story: {1}", _storyLevel, _round.Label) : _round.Label);
            return Progress?.NextTry is { } at && at > DateTime.Now && Progress.Next(DateTime.Now) == null
                ? _LF("Plan: everything left is on hold until {0}", at.ToString("t", CultureInfo.CurrentCulture))
                : _L("Plan: picking what to do next");
        }
    }

    public bool CanStart => !IsRunning && _clientState.IsLoggedIn && !_questController.IsRunning &&
                            _questController.AutomationType == EAutomationType.Manual && _configuration.Plan.Goals.Any(x => x.Enabled);

    public bool Start()
    {
        if (!CanStart)
        {
            PrintError(!_configuration.Plan.Goals.Any(x => x.Enabled)
                ? _L("The plan is empty. Add what you want done in the Plan window first.")
                : _L("Log in and stop the current run before starting the plan."));
            return false;
        }

        _stopPolicy.CancelEnding();
        _leveling.StartJob = JobLeveling.CurrentJob;
        Progress = new(_configuration.Plan.Goals);
        _entry = null;
        _round = null;
        _announced = null;
        _storyLevel = 0;
        _loggedOutSince = null;
        _startedAt = _lastUpdate = DateTime.Now;
        _nextTry = DateTime.MinValue;
        _phase = EPhase.Choosing;
        _runLog.Add(ERunEvent.Started, _LF("Plan started with {0} goals", Progress.Entries.Count));
        return true;
    }

    public void Cancel()
    {
        if (!IsRunning)
            return;

        bool working = _phase is EPhase.Tasks or EPhase.Quests;
        End(_L("Plan stopped by you"), ERunEvent.Stopped);
        if (working)
            _questController.StopFromUi("Plan cancelled");
        _stopPolicy.Apply(QuestStopPolicy.UiStopReason, wasAutomatic: true);
    }

    // Goes on with the next goal; this one counts as done.
    public void SkipCurrent()
    {
        if (_entry is not { } entry || !IsRunning)
            return;

        PlanProgress.Finish(entry, _L("Skipped by you"));
        if (_phase is EPhase.Tasks or EPhase.Quests)
        {
            _phase = EPhase.Choosing;
            _runKeeper.Forget();
            _questController.StopForPass("Plan goal skipped");
        }

        _nextTry = DateTime.Now + Settle;
    }

    public void Dispose()
    {
        _framework.Update -= Update;
        _questController.Stopped -= OnStopped;
        _questController.QuestCompleted -= OnQuestCompleted;
        _questController.StopWaiting -= Cancel;
        _runKeeper.HasOtherWork = null;
        _stopPolicy.HoldsEnd = null;
    }

    private void OnStopped(object? sender, StopEventArgs e)
    {
        if (!IsRunning)
            return;

        if (e.ByPlayer)
        {
            End(_L("Plan stopped by you"), ERunEvent.Stopped);
            return;
        }

        _stop = e;
    }

    private void OnQuestCompleted(object? sender, QuestCompletedEventArgs e)
    {
        if (!IsQuestRun || _entry is not { Goal.Kind: EGoal.Story } entry)
            return;

        Progress!.Succeeded(entry, 1);
        // The controller looks at this right after the event.
        if (entry.Goal.Count > 0 && entry.Count >= entry.Goal.Count - 1)
            _questController.StopAfterCurrentQuest = true;
    }

    private void Update(IFramework framework)
    {
        if (!IsRunning || Progress == null)
            return;

        DateTime now = DateTime.Now;
        TimeSpan passed = now - _lastUpdate;
        _lastUpdate = now;
        if (!_clientState.IsLoggedIn)
        {
            _loggedOutSince ??= now;
            if (now - _loggedOutSince > LogoutLimit)
                End(_L("Plan stopped: logged out"), ERunEvent.Stopped);
            return;
        }

        _loggedOutSince = null;
        if (_phase != EPhase.Choosing && _entry != null)
            _entry.Worked += passed;

        switch (_phase)
        {
            case EPhase.Choosing:
                Choose(now);
                break;
            case EPhase.Tasks:
                WatchTasks(now);
                break;
            case EPhase.Quests:
                WatchQuests(now);
                break;
        }
    }

    private void Choose(DateTime now)
    {
        if (now < _nextTry)
            return;

        _nextTry = now + Settle;
        if (_configuration.Plan.StopAfterHours > 0 && now - _startedAt > TimeSpan.FromHours(_configuration.Plan.StopAfterHours))
        {
            Finish(_LF("Plan ended after {0} hours", _configuration.Plan.StopAfterHours), finished: true);
            return;
        }

        if (Progress!.FailingSince is { } since && now - since > TimeSpan.FromHours(Math.Clamp(_configuration.Recovery.GiveUpHours, 1, 24)))
        {
            Finish(_LF("Plan gave up: nothing worked for {0} hours", _configuration.Recovery.GiveUpHours), finished: false);
            return;
        }

        // A plugin that never reported back would hold up the plan forever.
        if (_questController.HasExternalOperation)
            _runKeeper.ConfirmPlugins();
        if (!_runKeeper.CanResume || _stopPolicy.IsEnding)
            return;

        if (Progress.Next(now) is not { } entry)
        {
            if (!Progress.AllFinished)
                return;
            if (!_configuration.Plan.Loop)
            {
                Finish(_L("Plan done"), finished: true);
                return;
            }

            Progress.Restart();
            _nextTry = now + RepeatWait;
            return;
        }

        _entry = entry;
        if (entry.IsLimitReached)
        {
            Done(entry, _L("Done"), until: null);
            return;
        }

        _levelingForStory = entry.Goal.Kind == EGoal.Story && NeedsLevels();
        if (!_runners.TryGetValue(entry.Goal.Kind, out IGoalRunner? runner))
        {
            Done(entry, _L("This version can't do that"), until: null);
            return;
        }

        if (entry.Goal.Kind is EGoal.Dungeon or EGoal.Fates or EGoal.Hunts && CombatController.CantFight(JobLeveling.CurrentJob) &&
            _classJobUtils.StoryJobToSwitchTo() is { } fighter)
        {
            StartRound(entry, new(_LF("Switching to {0}", fighter)) { Tasks = [new SwitchClassJob.Task(fighter), new WaitAtEnd.WaitDelay()] });
            return;
        }

        GoalCheck check = _levelingForStory ? _leveling.Check(StoryJob, _storyLevel) : runner.Check(entry.Goal);
        switch (check.State)
        {
            case GoalCheck.EState.Done:
                Done(entry, check.Note, check.Until);
                return;
            case GoalCheck.EState.Blocked:
                PlanProgress.Hold(entry, check.Until ?? now + NoLevelingWait, check.Note);
                _runLog.Add(ERunEvent.Skipped, _LF("{0} is on hold: {1}", GoalNames.Of(entry.Goal), check.Note ?? ""));
                return;
        }

        // Quest runs repair on their own, between quests.
        if (entry.Goal.Kind is not (EGoal.Story or EGoal.Dailies or EGoal.Command) || _levelingForStory)
            if (_configuration.Plan.Repair && now >= _nextRepair && _repair.CreateTasks() is { Count: > 0 } tasks)
            {
                _nextRepair = now + RepairWait;
                StartRound(entry, new(_L("Repairing gear")) { Tasks = tasks, IsExtra = true });
                return;
            }

        Announce(entry);
        StartRound(entry, _levelingForStory ? _leveling.CreateRound(StoryJob) : runner.CreateRound(entry.Goal));
    }

    // The job the story is done on, or the current one.
    private Job StoryJob => _classJobUtils.StoryJobToSwitchTo() ?? JobLeveling.CurrentJob;

    private bool NeedsLevels()
    {
        if (_storyLevel == 0)
            return false;
        if (_leveling.Check(StoryJob, _storyLevel).State != GoalCheck.EState.Done)
            return true;

        _storyLevel = 0;
        return false;
    }

    private void StartRound(Entry entry, GoalRound? round)
    {
        if (round == null)
        {
            Fail(entry, _L("Couldn't find anything to do for it"));
            return;
        }

        _round = round;
        _stop = null;
        _roundReached = false;
        _idle.Reset();
        _logger.LogInformation("Plan round for {Goal}: {Label}", entry.Goal.Kind, round.Label);
        if (round.StartRun is { } startRun)
        {
            _stopPolicy.NeededLevel = null;
            _phase = EPhase.Quests;
            startRun();
            // The run can end, or the player can stop it, before this returns.
            if (_phase == EPhase.Quests && _stop == null && _questController.AutomationType == EAutomationType.Manual)
                Fail(entry, _L("It would not start"));
            else if (_phase == EPhase.Quests && entry.Goal is { Kind: EGoal.Story, Count: 1 })
                _questController.StopAfterCurrentQuest = true;
            return;
        }

        _phase = EPhase.Tasks;
        if (!_questController.TryRunPlanTasks([.. round.Tasks, new RoundEnd.Task(() => _roundReached = true)]))
            Fail(entry, _questController.ExternalBlockReason ?? _L("It would not start"));
    }

    private void WatchTasks(DateTime now)
    {
        if (_questController.IsRunning || _questController.IsRecovering)
        {
            ITask? task = _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask;
            bool busy = _questController.HasExternalOperation || _gameFunctions.IsOccupied() || task is CommandStep.Task or FateStep.Wait ||
                        _objectTable[0] == null || _condition.Any(ConditionFlag.InCombat, ConditionFlag.BoundByDuty, ConditionFlag.BetweenAreas);
            if (_idle.Update(task, _objectTable[0]?.Position ?? Vector3.Zero, busy, IdleLimit))
                _questController.StopForPass("Nothing happened");
            return;
        }

        bool ok = _roundReached && _stop == null;
        GoalRound round = _round!;
        if (round.IsExtra)
        {
            if (!ok)
                _runLog.Add(ERunEvent.Problem, _LF("{0}: {1}", round.Label, _stop?.Detail ?? _stop?.Reason ?? _L("It didn't work, carrying on")));
            Next(now + Settle);
            return;
        }

        round.Ended?.Invoke(ok);
        if (!ok)
        {
            Fail(_entry!, _stop?.Detail ?? _stop?.Reason ?? _L("It was cut short, or you were defeated"));
            return;
        }

        Progress!.Succeeded(_entry!, _levelingForStory ? 0 : round.Count());
        Next(now + Settle);
    }

    private void WatchQuests(DateTime now)
    {
        Entry entry = _entry!;
        if (_questController.AutomationType != EAutomationType.Manual)
        {
            if (entry.Goal.Kind != EGoal.Story || entry.Goal.Minutes == 0 || !entry.IsLimitReached)
                return;
            _questController.StopAfterCurrentQuest = true;
            if (entry.Worked > TimeSpan.FromMinutes(entry.Goal.Minutes) + FinishQuestTime)
                _questController.StopForPass("Plan time limit");
            return;
        }

        if (_runKeeper.IsWaiting)
            return;

        StopEventArgs? stop = _stop;
        if (entry.IsLimitReached)
            Done(entry, _L("Done"), until: null);
        else if (stop == null || stop.Kind != QuestController.FinishedReason)
            Fail(entry, stop?.Detail ?? stop?.Reason ?? _L("It stopped"));
        else if (entry.Goal.Kind == EGoal.Dailies)
            Done(entry, _L("Done for today"), GameResets.DailyLocal);
        else if (_stopPolicy.NeededLevel is { } level && stop.Reason is QuestController.LevelTooHighReason or QuestController.NoQuestReason)
            StoryNeedsLevel(entry, level);
        else if (stop.Reason == QuestController.NoQuestReason && SetAsideQuests.Failed.Count > 0)
        {
            PlanProgress.Hold(entry, now + SkippedQuestsWait, _LF("{0} quests failed and get another try later", SetAsideQuests.Failed.Count));
            _runLog.Add(ERunEvent.Waiting, _LF("{0} is on hold: {1}", GoalNames.Of(entry.Goal), entry.Note ?? ""));
            Next(now + Settle);
        }
        else
            Done(entry, stop.Reason == QuestController.NoQuestReason ? _L("No quests left") : _L("Reached your stop condition"), until: null);
    }

    private void StoryNeedsLevel(Entry entry, int level)
    {
        _stopPolicy.NeededLevel = null;
        if (!_configuration.Plan.LevelForStory)
        {
            Done(entry, _LF("The next quest needs level {0}", level), until: null);
            return;
        }

        _storyLevel = level;
        _runLog.Add(ERunEvent.Done, _LF("The next quest needs level {0}, leveling first", level));
        Next(DateTime.Now + Settle);
    }

    private void Next(DateTime at)
    {
        _phase = EPhase.Choosing;
        _nextTry = at;
        _stop = null;
        // Armed for this run only.
        _questController.StopAfterCurrentQuest = false;
    }

    private void Done(Entry entry, string? note, DateTime? until)
    {
        _runLog.Add(ERunEvent.Done, _LF("{0}: {1}", GoalNames.Of(entry.Goal), note ?? _L("Done")));
        // Without a repeat a goal that comes back tomorrow would keep the plan from ending.
        if (until is { } at && _configuration.Plan.Loop)
            PlanProgress.Hold(entry, at, note);
        else
            PlanProgress.Finish(entry, note);
        Next(DateTime.Now + Settle);
    }

    private void Fail(Entry entry, string reason)
    {
        bool held = Progress!.Failed(entry, DateTime.Now, reason);
        _logger.LogWarning("Plan goal {Goal} failed: {Reason}", entry.Goal.Kind, reason);
        _runLog.Add(held ? ERunEvent.Skipped : ERunEvent.Problem, held
            ? _LF("{0} keeps failing, trying again at {1}: {2}", GoalNames.Of(entry.Goal), entry.NotBefore!.Value.ToString("t", CultureInfo.CurrentCulture), reason)
            : _LF("{0}: {1}", GoalNames.Of(entry.Goal), reason));
        Next(DateTime.Now + RetryWait);
    }

    private void Announce(Entry entry)
    {
        string name = GoalNames.Of(entry.Goal);
        if (_announced == name)
            return;

        _announced = name;
        _runLog.Add(ERunEvent.Started, name);
        _chatGui.Print(_LF("Plan: {0}", name), CommandHandler.MessageTag, CommandHandler.TagColor);
    }

    private void Finish(string text, bool finished)
    {
        End(text, finished ? ERunEvent.Done : ERunEvent.Stopped);
        _stopPolicy.Apply(text, wasAutomatic: true, finished);
    }

    private void End(string text, ERunEvent logAs)
    {
        _phase = EPhase.Idle;
        _entry = null;
        _round = null;
        _stop = null;
        _logger.LogInformation("Plan ended: {Text}", text);
        _runLog.Add(logAs, text);
        _chatGui.Print(text, CommandHandler.MessageTag, CommandHandler.TagColor);
    }

    private void PrintError(string text) => _chatGui.PrintError(text, CommandHandler.MessageTag, CommandHandler.TagColor);
}
