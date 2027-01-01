using ECommons.ExcelServices;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Interactions;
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
    // Nothing ran, so there is nothing to wait for.
    private static readonly TimeSpan Quick = TimeSpan.FromSeconds(0.25);
    private static readonly TimeSpan RetryWait = TimeSpan.FromSeconds(15);
    private static readonly TimeSpan SkippedQuestsWait = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan BlockedWait = TimeSpan.FromMinutes(20);
    private static readonly TimeSpan IdleLimit = TimeSpan.FromMinutes(6);
    private static readonly TimeSpan FightLimit = TimeSpan.FromMinutes(12);
    private const string TooLong = "It took too long";
    private static readonly TimeSpan RoundLimit = TimeSpan.FromMinutes(75);
    private static readonly TimeSpan FinishQuestTime = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan WayTime = TimeSpan.FromMinutes(8);
    private static readonly TimeSpan WayEvery = TimeSpan.FromSeconds(5);
    // Longer than any talk, and than most duties.
    private static readonly TimeSpan BlockedLimit = TimeSpan.FromMinutes(45);
    private static readonly TimeSpan LogoutLimit = TimeSpan.FromMinutes(2);
    private static readonly TimeSpan RepeatWait = TimeSpan.FromMinutes(1);
    // The game shows rewards and used up items a moment later.
    private static readonly TimeSpan ProofWait = TimeSpan.FromSeconds(6);
    private static readonly TimeSpan ProofEvery = TimeSpan.FromSeconds(0.5);
    private static readonly TimeSpan SaveEvery = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan OfferEvery = TimeSpan.FromSeconds(5);

    private readonly BusyWatch _busy = new();
    private readonly Dictionary<EGoal, IGoalRunner> _runners;
    private readonly JobLeveling _leveling;
    private readonly Upkeep _upkeep;
    private readonly PlanSave _save;
    private readonly ClassJobUtils _classJobUtils;
    private readonly QuestController _questController;
    private readonly QuestStopPolicy _stopPolicy;
    private readonly RunKeeper _runKeeper;
    private readonly GroupDuty _groupDuty;
    private readonly OperationCoordinator _operations;
    private readonly FailedDuties _failedDuties;
    private readonly StoryAhead _storyAhead;
    private readonly RunLog _runLog;
    private readonly TrackRecord _trackRecord;
    private readonly WorkTimes _times;
    private readonly TestBook _tests;
    private readonly RunSummary _summary;
    private readonly GameFunctions _gameFunctions;
    private readonly Configuration _configuration;
    private readonly IClientState _clientState;
    private readonly IObjectTable _objectTable;
    private readonly ICondition _condition;
    private readonly IFramework _framework;
    private readonly IChatGui _chatGui;
    private readonly ILogger<Planner> _logger;
    private readonly IdleWatch _idle = new();
    private readonly ScreenNotes _notes = new();

    private EPhase _phase;
    private Entry? _entry;
    private GoalRound? _round;
    private bool _roundReached;
    private bool _levelingForStory;
    private int _storyLevel;
    private StopEventArgs? _stop;
    private DateTime _startedAt;
    private DateTime _lastUpdate;
    private DateTime? _proofBy;
    private DateTime _nextProof;
    private DateTime _roundSince;
    private DateTime _roundStart;
    private DateTime _questSince;
    private DateTime _nextTry;
    private DateTime _nextWay;
    private DateTime? _waySince;
    private bool _stopsForWay;
    private bool _makesWay;
    private Entry? _awaitsDuty;
    private DateTime? _loggedOutSince;
    private string? _announced;
    private ulong? _character;
    private DateTime _nextSave;
    private DateTime _nextOffer;
    private bool _offered;
    // Why the next goal can't start yet.
    private string? _blocker;
    private DateTime? _blockedSince;
    private Action? _watchedGil;

    public Planner(IEnumerable<IGoalRunner> runners, JobLeveling leveling, Upkeep upkeep, PlanSave save, ClassJobUtils classJobUtils,
        QuestController questController, RunSummary summary, QuestStopPolicy stopPolicy, RunKeeper runKeeper, GroupDuty groupDuty, StoryAhead storyAhead, RunLog runLog, TrackRecord trackRecord, WorkTimes times, TestBook tests, GameFunctions gameFunctions, Configuration configuration,
        IClientState clientState, IObjectTable objectTable, ICondition condition, IFramework framework, IChatGui chatGui, OperationCoordinator operations, FailedDuties failedDuties, ILogger<Planner> logger)
    {
        _runners = runners.ToDictionary(x => x.Kind);
        _leveling = leveling;
        _upkeep = upkeep;
        _save = save;
        _summary = summary;
        _classJobUtils = classJobUtils;
        _questController = questController;
        _stopPolicy = stopPolicy;
        _runKeeper = runKeeper;
        _groupDuty = groupDuty;
        _operations = operations;
        _failedDuties = failedDuties;
        _storyAhead = storyAhead;
        _runLog = runLog;
        _trackRecord = trackRecord;
        _times = times;
        _tests = tests;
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
        _runKeeper.InPlan = () => IsRunning;
        _runKeeper.HasOtherWork = () => IsQuestRun && HasOther(_entry!, DateTime.Now);
        _stopPolicy.HoldsEnd = () => IsRunning;
        _summary.HasPlan = () => IsRunning;
        _framework.Update += Update;
    }

    private bool _stoppedByPlayer;
    private bool _isTest;

    public bool IsRunning => _phase != EPhase.Idle;
    public bool IsTesting => IsRunning && _isTest;
    public PlanProgress? Progress { get; private set; }
    public IEnumerable<EGoal> Kinds => _runners.Keys.Order();
    public Entry? Current => IsRunning ? _entry : null;

    // What is left of the last plan, or of another character, says nothing about the next one.
    internal void Forget()
    {
        if (IsRunning)
            return;

        _leveling.Begin();
        foreach (IGoalRunner runner in _runners.Values)
            runner.Begin();
    }

    // For the window, before the plan runs.
    internal GoalCheck Check(Configuration.PlanGoal goal)
    {
        try
        {
            return _runners.TryGetValue(goal.Kind, out IGoalRunner? runner) ? runner.Check(goal) : GoalCheck.Blocked(_L("This version can't do that"));
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Couldn't check {Goal}", goal.Kind);
            return GoalCheck.Blocked(e.Message);
        }
    }

    internal GoalOutlook? Look(Configuration.PlanGoal goal)
    {
        try
        {
            return _runners.TryGetValue(goal.Kind, out IGoalRunner? runner) ? runner.Look(goal) : null;
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Couldn't look ahead at {Goal}", goal.Kind);
            return null;
        }
    }

    public bool IsQuestRun => _phase == EPhase.Quests && _entry != null;

    public IEnumerable<uint> ZonesAhead() => !IsRunning || Progress == null
        ? []
        : PlanProgress.Zones(Progress.ComingUp(_phase == EPhase.Choosing ? null : _entry, DateTime.Now), NextZones,
            x => Check(x).State == GoalCheck.EState.Ready);

    private List<uint> NextZones(Configuration.PlanGoal goal)
    {
        try
        {
            IEnumerable<uint> zones = _runners.TryGetValue(goal.Kind, out IGoalRunner? runner) ? runner.NextZones(goal) : [];
            return [.. _levelingForStory && goal == _entry?.Goal ? _leveling.NextZones(StoryJob).Concat(zones) : zones];
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Couldn't tell the next zones of {Goal}", goal.Kind);
            return [];
        }
    }

    public string? Status
    {
        get
        {
            if (!IsRunning)
                return null;
            if (_phase != EPhase.Choosing && _entry != null && _round != null)
                return _LF("Plan: {0}", _levelingForStory ? _LF("leveling to {0} for the story: {1}", _storyLevel, _round.Label) : _round.Label);
            if (Progress?.FirstBack is { NotBefore: { } at } back && at > DateTime.Now && Progress.Next(DateTime.Now) == null)
                return back.Note is { Length: > 0 } why
                    ? _LF("Plan: everything left is on hold until {0}: {1}", at.ToString("t", CultureInfo.CurrentCulture), why)
                    : _LF("Plan: everything left is on hold until {0}", at.ToString("t", CultureInfo.CurrentCulture));
            return _blocker != null ? _LF("Plan: can't go on yet: {0}", _blocker) : _L("Plan: picking what to do next");
        }
    }

    public bool CanStart => CanTest && _configuration.Plan.Goals.Any(x => x.Enabled);

    public bool CanTest => !IsRunning && _clientState.IsLoggedIn && !_questController.IsRunning &&
                           _questController.AutomationType == EAutomationType.Manual;

    // Whether the last plan of this character can go on where it stopped.
    public bool CanContinue => CanStart && _save.For(CharacterRun.CurrentId, DateTime.Now) != null;

    // Stopping a plan to help it along shouldn't end it.
    public bool OffersContinue => _stoppedByPlayer && CanContinue;

    public void LeaveStopped() => _stoppedByPlayer = false;

    public bool Start() => Start(null);

    public bool Continue()
    {
        if (_save.For(CharacterRun.CurrentId, DateTime.Now) is { } save)
            return Start(save);

        PrintError(_L("There is no plan to go on with. Start it from the beginning instead."));
        return false;
    }

    // Tries each of these once. The player's own plan, its progress and what comes after it are left alone.
    public bool StartTest(IReadOnlyList<Configuration.PlanGoal> goals)
    {
        if (!CanTest || goals.Count == 0)
            return false;

        Begin(goals, save: null, isTest: true);
        return true;
    }

    private bool Start(PlanSave.State? save)
    {
        if (!CanStart)
        {
            PrintError(!_configuration.Plan.Goals.Any(x => x.Enabled)
                ? _L("The plan is empty. Add what you want done in the Plan window first.")
                : _L("Log in and stop the current run before starting the plan."));
            return false;
        }

        Begin(_configuration.Plan.Goals, save, isTest: false);
        return true;
    }

    private void Begin(IReadOnlyList<Configuration.PlanGoal> goals, PlanSave.State? save, bool isTest)
    {
        _isTest = isTest;
        _stoppedByPlayer = false;
        _stopPolicy.CancelEnding();
        _runKeeper.Forget();
        // The player may have fixed what was wrong before the last one.
        if (save == null && !isTest)
        {
            _failedDuties.Clear();
            _leveling.ForgetFailures();
        }

        _leveling.Begin(save == null ? null : (Job)save.StartJob);
        foreach (IGoalRunner runner in _runners.Values)
            runner.Begin();
        Progress = new(goals);
        if (save != null)
            PlanSave.Restore(Progress, save.Items);
        _character = CharacterRun.CurrentId;
        _offered = true;
        _entry = null;
        _round = null;
        _announced = null;
        _storyLevel = save?.StoryLevel ?? 0;
        _loggedOutSince = null;
        _upkeep.Reset();
        _busy.Reset();
        _blocker = null;
        _blockedSince = null;
        _lastUpdate = DateTime.Now;
        _nextSave = _lastUpdate + SaveEvery;
        _startedAt = _lastUpdate - (save?.Ran ?? TimeSpan.Zero);
        _nextTry = DateTime.MinValue;
        _phase = EPhase.Choosing;
        _runLog.Add(ERunEvent.Started, isTest ? _LF("Testing {0} features", Progress.Entries.Count) : save == null
            ? _LF("Plan started with {0} goals", Progress.Entries.Count)
            : _LF("Plan goes on, {0} of {1} goals are already done", Progress.Entries.Count(x => x.Finished), Progress.Entries.Count));
    }

    public void Cancel()
    {
        if (!IsRunning)
            return;

        bool working = _phase is EPhase.Tasks or EPhase.Quests;
        _stoppedByPlayer = !_isTest;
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
        _questController.StopAfterCurrentQuest = false;
        if (_phase is EPhase.Tasks or EPhase.Quests)
        {
            _phase = EPhase.Choosing;
            _runKeeper.Forget();
            _questController.StopForPass("Plan goal skipped");
        }

        _nextTry = DateTime.Now + Settle;
    }

    private void Save(bool interrupted)
    {
        if (!_isTest && Progress != null && _character is { } character)
            _save.Write(new(character, DateTime.Now, DateTime.Now - _startedAt, (uint)(_leveling.StartJob ?? Job.ADV), _storyLevel, interrupted, PlanSave.Read(Progress)));
    }

    // Once, after the update, reload or crash that ended it.
    private void Offer(DateTime now)
    {
        if (_offered || now < _nextOffer)
            return;

        _nextOffer = now + OfferEvery;
        if (!CanContinue || _save.For(CharacterRun.CurrentId, now) is not { } save)
            return;

        _offered = true;
        if (save.Interrupted)
            _chatGui.Print(_L("Your plan was interrupted. Press Continue in the Plan window or type /tireless plan continue to go on where it stopped."),
                CommandHandler.MessageTag, CommandHandler.TagColor);
    }

    public void Dispose()
    {
        if (IsRunning)
            Save(interrupted: true);
        _framework.Update -= Update;
        _questController.Stopped -= OnStopped;
        _questController.QuestCompleted -= OnQuestCompleted;
        _questController.StopWaiting -= Cancel;
        _runKeeper.InPlan = null;
        _runKeeper.HasOtherWork = null;
        _stopPolicy.HoldsEnd = null;
        _summary.HasPlan = null;
    }

    private void OnStopped(object? sender, StopEventArgs e)
    {
        if (!IsRunning)
            return;

        if (e.ByPlayer)
        {
            _stoppedByPlayer = !_isTest;
            End(_L("Plan stopped by you"), ERunEvent.Stopped);
            // Also ends a character list, which doesn't hear about it from a round's tasks.
            _stopPolicy.Apply(QuestStopPolicy.UiStopReason, wasAutomatic: true);
            return;
        }

        _stop = e;
    }

    private void OnQuestCompleted(object? sender, QuestCompletedEventArgs e)
    {
        if (!IsQuestRun || _entry is not { Goal.Kind: EGoal.Story } entry)
            return;

        Progress!.Succeeded(entry, 1);
        _times.Note(WorkTimes.Quest, 1, DateTime.Now - _questSince);
        _questSince = DateTime.Now;
        // The controller looks at this right after the event.
        if (entry.Goal.Count > 0 && entry.Count >= entry.Goal.Count - 1)
            _questController.StopAfterCurrentQuest = true;
    }

    private void Update(IFramework framework)
    {
        DateTime now = DateTime.Now;
        if (!IsRunning || Progress == null)
        {
            Offer(now);
            return;
        }

        TimeSpan passed = now - _lastUpdate;
        _lastUpdate = now;
        if (!_clientState.IsLoggedIn)
        {
            _loggedOutSince ??= now;
            if (now - _loggedOutSince > LogoutLimit && _runKeeper.WaitsForLogin?.Invoke() != true)
                EndLoggedOut();
            return;
        }

        _loggedOutSince = null;
        if (now >= _nextSave)
        {
            _nextSave = now + SaveEvery;
            Save(interrupted: true);
        }

        if (_phase != EPhase.Choosing && _entry != null)
            _entry.Worked += passed;

        try
        {
            if (_phase != EPhase.Choosing && now >= _nextWay)
            {
                _nextWay = now + WayEvery;
                MakeWay(now);
            }

            if (_phase == EPhase.Tasks && !_makesWay && _questController.IsRunning && _runKeeper.MakesRoom)
            {
                _makesWay = true;
                _questController.StopForPass("Making room for your duty");
            }

            // The player has run it, so these quests can go on.
            if (_awaitsDuty != null && _groupDuty.Waiting == null)
            {
                _awaitsDuty.NotBefore = null;
                _awaitsDuty = null;
            }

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
        catch (Exception e)
        {
            // One broken goal must not keep the others from running.
            _logger.LogError(e, "Plan error in {Phase}", _phase);
            if (_entry is { } entry)
                Fail(entry, e.Message);
            else
                _nextTry = now + RetryWait;
        }
    }

    internal void EndLoggedOut()
    {
        string text = _L("Plan stopped: logged out");
        End(text, ERunEvent.Stopped, interrupted: true);
        _offered = false;
        _stopPolicy.ApplyLoggedOut(text);
    }

    private void Choose(DateTime now)
    {
        if (now < _nextTry)
            return;

        _nextTry = now + Settle;
        if (PlanOvertime(now) > TimeSpan.Zero)
        {
            Finish(_LF("Plan ended after {0} hours", _configuration.Plan.StopAfterHours), finished: true);
            return;
        }

        if (!(Loops && Progress!.ComesBack) && Progress!.FailingSince is { } since && now - since > TimeSpan.FromHours(Math.Clamp(_configuration.Recovery.GiveUpHours, 1, 24)))
        {
            if (Progress.IsStuck)
                Finish(_L("Plan done, except for goals that can't be done right now"), finished: true);
            else
                Finish(_LF("Plan gave up: nothing worked for {0} hours", _configuration.Recovery.GiveUpHours),
                    // The next character may have more luck.
                    finished: _stopPolicy.IsListRun);
            return;
        }

        // A plugin that never reported back would hold up the plan forever.
        if (_questController.HasExternalOperation)
            _runKeeper.ConfirmPlugins();
        if (!_runKeeper.CanResume || _stopPolicy.IsEnding)
        {
            _blocker = _runKeeper.Blocker;
            _busy.Restart(now);
            _blockedSince ??= now;
            // Something that never ends would otherwise hold up the plan for good.
            if (now - _blockedSince > BlockedLimit)
                Progress.NoteIdle(now);
            return;
        }

        _blocker = null;
        _blockedSince = null;
        if (Progress.Next(now) is not { } entry)
        {
            // What can't be done now may be possible later, but another character needn't wait for that.
            bool stuck = Progress.IsStuck && _stopPolicy.IsListRun;
            if (!Loops && (Progress.AllFinished || stuck))
            {
                Finish(_isTest ? _L("Test done. The results are on the test page.") : stuck ? _L("Plan done, except for goals that can't be done right now") : _L("Plan done"), finished: true);
                return;
            }

            if (!Progress.StartsOver(Loops))
            {
                Progress.NoteIdle(now);
                return;
            }

            Progress.Restart();
            _nextTry = now + RepeatWait;
            return;
        }

        _entry = entry;
        entry.IsDoneForNow = false;
        if (entry.IsLimitReached)
        {
            Done(entry, _L("Done"), until: null);
            return;
        }

        if (WaitsForPlugin(ref entry, now))
            return;

        _entry = entry;
        entry.IsDoneForNow = false;
        _levelingForStory = entry.Goal.Kind == EGoal.Story && NeedsLevels();
        if (!_runners.TryGetValue(entry.Goal.Kind, out IGoalRunner? runner))
        {
            Done(entry, _L("This version can't do that"), until: null);
            return;
        }

        if (entry.Goal.Kind is EGoal.Dungeon or EGoal.Fates or EGoal.Hunts && CombatController.CantFight(JobLeveling.CurrentJob) &&
            _classJobUtils.StoryJobToSwitchTo() is { } fighter)
        {
            StartRound(entry, new(_LF("Switching to {0}", fighter)) { Tasks = [new SwitchClassJob.Task(fighter), new WaitAtEnd.WaitDelay()], IsStep = true });
            return;
        }

        if (NeedsStartJob(entry.Goal.Kind) is { } usual)
        {
            StartRound(entry, JobLeveling.SwitchRound(usual));
            return;
        }

        // Quest runs do this on their own, between quests. It goes before the check, because full bags can block a goal.
        if ((entry.Goal.Kind is not (EGoal.Story or EGoal.Dailies or EGoal.Command) || _levelingForStory) && _upkeep.Next(now) is { } extra)
        {
            StartRound(entry, extra);
            return;
        }

        GoalCheck check = _levelingForStory ? _leveling.Check(StoryJob, _storyLevel) : runner.Check(entry.Goal);
        switch (check.State)
        {
            case GoalCheck.EState.Done:
                Done(entry, check.Note, check.Until);
                return;
            case GoalCheck.EState.Blocked when _isTest:
                Conclude(entry, ETestResult.NotNow, check.Note);
                return;
            case GoalCheck.EState.Blocked when check is { IsWait: true, Until: { } until }:
                PlanProgress.Wait(entry, until, check.Note);
                _nextTry = now + Quick;
                _runLog.Add(ERunEvent.Waiting, _LF("{0} is on hold: {1}", GoalNames.Of(entry.Goal), check.Note ?? ""));
                return;
            case GoalCheck.EState.Blocked:
                PlanProgress.Block(entry, check.Until ?? now + BlockedWait, check.Note);
                _nextTry = now + Quick;
                if (entry.Blocks == 1)
                    _runLog.Add(ERunEvent.Skipped, _LF("{0} is on hold: {1}", GoalNames.Of(entry.Goal), check.Note ?? ""));
                return;
        }

        // It can go on, so earlier blocks no longer count. The story always looks ready, even when it isn't.
        if (entry.Goal.Kind != EGoal.Story || _levelingForStory)
            entry.Blocks = 0;

        GoalRound? round = _levelingForStory ? _leveling.CreateRound(StoryJob) : runner.CreateRound(entry.Goal);
        if (!_isTest && round is { CanYield: true } && OtherHere(entry, now) is { } other)
        {
            _logger.LogInformation("'{Label}' can wait, {Goal} has something to do here", round.Label, other.Goal.Kind);
            _levelingForStory = false;
            _entry = entry = other;
            entry.IsDoneForNow = false;
            round = _runners[other.Goal.Kind].CreateRound(other.Goal);
        }

        Announce(entry);
        StartRound(entry, round);
    }

    // Another plugin that is still at work, or doesn't answer, is no failure of a goal. After a while, one that goes without it gets its turn.
    private bool WaitsForPlugin(ref Entry entry, DateTime now)
    {
        _operations.Ignored = null;
        IOperationProvider? plugin = _operations.Providers.FirstOrDefault(x => x.GetStartBlockReason() != null);
        string? reason = plugin?.GetStartBlockReason();
        if (_busy.Update(reason == null ? null : plugin!.Name, _objectTable[0]?.Position ?? Vector3.Zero, now))
            _runLog.Add(ERunEvent.Waiting, reason!);
        if (reason == null)
            return false;

        // Only one can be left out.
        if (_busy.IsPast && _operations.Providers.All(x => x == plugin || x.GetStartBlockReason() == null) &&
            Progress!.Due(now).FirstOrDefault(x => CanGoWithout(x, plugin!)) is { } other)
        {
            _operations.Ignored = plugin;
            entry = other;
            return false;
        }

        if (_busy.IsPast && _isTest)
        {
            Conclude(entry, ETestResult.NotNow, reason);
            return true;
        }

        _blocker = reason;
        // Nothing else can be done, so this must not go on forever.
        if (_busy.IsPast)
            Progress!.NoteIdle(now);
        return true;
    }

    private bool CanGoWithout(Entry entry, IOperationProvider plugin) =>
        !entry.IsLimitReached && !Uses(entry, plugin) && Check(entry.Goal).State == GoalCheck.EState.Ready;

    private bool NeedsBusyPlugin(Entry entry) => _operations.Ignored is { } plugin && Uses(entry, plugin);

    private static bool Uses(Entry entry, IOperationProvider plugin) =>
        GoalPlugins.For(entry.Goal, JobLeveling.CurrentJob).Contains(GoalPlugins.NameOf(plugin));

    // Something more important won't wait, such as a boat. Quests get the time to finish first.
    private void MakeWay(DateTime now)
    {
        bool urgent = _round?.IsExtra != true &&
                      Progress!.DueBefore(_entry!, now).Any(x => !NeedsBusyPlugin(x) && _runners.TryGetValue(x.Goal.Kind, out IGoalRunner? runner) &&
                                                                 runner.CannotWait(x.Goal) && Check(x.Goal).State == GoalCheck.EState.Ready);
        if (!urgent)
        {
            _waySince = null;
            if (_stopsForWay)
                _stopsForWay = _questController.StopAfterCurrentQuest = false;
            return;
        }

        _waySince ??= now;
        if (_phase == EPhase.Quests && _round?.IsDone == null && !_questController.StopAfterCurrentQuest)
            _stopsForWay = _questController.StopAfterCurrentQuest = true;
        if (now - _waySince < WayTime || _condition[ConditionFlag.InCombat] || _condition[ConditionFlag.BoundByDuty] ||
            _gameFunctions.IsOccupied() || !_questController.IsRunning && _questController.AutomationType == EAutomationType.Manual)
            return;

        _makesWay = true;
        _runKeeper.Forget();
        _questController.StopForPass("Making way");
    }

    // Neither done nor failed: it goes on later.
    private void GiveWay(Entry entry)
    {
        _runLog.Add(ERunEvent.Waiting, _LF("{0} makes way and goes on later", GoalNames.Of(entry.Goal)));
        Next(DateTime.Now + Settle);
    }

    // Saves coming back to this zone later.
    private Entry? OtherHere(Entry entry, DateTime now) => Progress!.Entries.FirstOrDefault(x =>
        x != entry && !x.Finished && !x.IsLimitReached && (x.NotBefore == null || x.NotBefore <= now) && !NeedsBusyPlugin(x) &&
        Check(x.Goal).State == GoalCheck.EState.Ready && _runners[x.Goal.Kind].HasWorkHere(x.Goal));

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

    // Another goal may have left the player on a job that is too weak for this one.
    private Job? NeedsStartJob(EGoal kind)
    {
        Job current = JobLeveling.CurrentJob;
        bool cantFight = CombatController.CantFight(current);
        // A plan that was started on a crafter has to fight with the job from the settings, or the strongest one.
        if (_leveling.StartJob is not { } start || start == Job.ADV)
            return null;
        if (CombatController.CantFight(start) || !ClassJobUtils.CanEquip(start))
            start = _classJobUtils.LookupConfiguredJob(EExtendedClassJob.ConfiguredCombatJob);
        bool matters = kind is EGoal.WondrousTails or EGoal.Sightseeing or EGoal.Aetherytes ||
                       !cantFight && kind is EGoal.Story or EGoal.Dungeon or EGoal.Fates or EGoal.Hunts;
        return matters && start != Job.ADV && start != current && !CombatController.CantFight(start) &&
               (cantFight || JobLeveling.LevelOf(current) < JobLeveling.LevelOf(start)) && ClassJobUtils.CanEquip(start)
            ? start
            : null;
    }

    private void StartRound(Entry entry, GoalRound? round)
    {
        if (round == null)
        {
            // Looking for something to do may have shown why there is nothing.
            GoalCheck check = _levelingForStory ? _leveling.Check(StoryJob, _storyLevel) : Check(entry.Goal);
            Fail(entry, check is { State: GoalCheck.EState.Blocked, Note: { Length: > 0 } why } ? why : _L("Couldn't find anything to do for it"));
            return;
        }

        _round = round;
        _stop = null;
        _waySince = null;
        _stopsForWay = _makesWay = false;
        _roundReached = false;
        _proofBy = null;
        _notes.Clear();
        _roundSince = _roundStart = _questSince = DateTime.Now;
        _idle.Reset();
        _watchedGil = round.Tasks.Any(x => x is Craft.Task) ? _leveling.WatchGil() : null;
        _logger.LogInformation("Plan round for {Goal}: {Label}", entry.Goal.Kind, round.Label);
        if (round.StartRun is { } startRun)
        {
            _stopPolicy.NeededLevel = null;
            _phase = EPhase.Quests;
            startRun();
            // The run can end, or the player can stop it, before this returns.
            if (_phase == EPhase.Quests && _stop == null && _questController.AutomationType == EAutomationType.Manual)
                FailStart(entry);
            else if (_phase == EPhase.Quests && entry.Goal is { Kind: EGoal.Story, Count: > 0 } && entry.Count >= entry.Goal.Count - 1)
                _questController.StopAfterCurrentQuest = true;
            return;
        }

        _phase = EPhase.Tasks;
        if (!_questController.TryRunPlanTasks([.. round.Tasks, new RoundEnd.Task(() => _roundReached = true)]))
            FailStart(entry);
    }

    private void FailStart(Entry entry)
    {
        // It became busy in between, which the next look at the goals waits for.
        if (!_operations.CanPrepareQuestTasks(out string? reason) && reason != null)
            Next(DateTime.Now + Settle);
        else
            Fail(entry, _questController.ExternalBlockReason ?? _L("It would not start"));
    }

    private void WatchStandstill(DateTime now)
    {
        ITask? task = _questController.TaskQueue.CurrentTaskExecutor?.CurrentTask;
        bool elsewhere = _questController.HasExternalOperation || task is CommandStep.Task or OceanStep.Task || _condition[ConditionFlag.BoundByDuty];
        bool busy = elsewhere || _questController.WaitsForMap || _gameFunctions.IsOccupied() || task is FateStep.Wait || _objectTable[0] == null || _condition[ConditionFlag.BetweenAreas];
        if (elsewhere)
            _roundSince = now;
        // A fight can stand still for a while.
        if (_idle.Update(task, _objectTable[0]?.Position ?? Vector3.Zero, busy, _condition[ConditionFlag.InCombat] ? FightLimit : IdleLimit))
            StopRound("Nothing happened");
        else if (now - _roundSince > RoundLimit || task is not CommandStep.Task && now - _roundStart > (_round?.Limit ?? RoundLimit))
            StopRound(TooLong);
    }

    private void StopRound(string reason)
    {
        // Otherwise the same dungeon is picked again right away.
        (_questController.TaskQueue.CurrentTaskExecutor as Duty.StartAutoDutyExecutor)?.LeaveOut();
        _questController.StopForPass(reason);
    }

    // The player's own stop condition, rather than a problem with the quest.
    internal static bool IsStopCondition(string? kind, string? reason) =>
        kind == QuestController.FinishedReason && reason is not (null or QuestController.FinishedReason or QuestController.NoQuestReason or
            QuestController.LevelTooHighReason or QuestController.GroupDutyReason);

    private void WatchTasks(DateTime now)
    {
        if (_questController.IsRunning || _questController.IsRecovering)
        {
            _notes.Look(now);
            WatchStandstill(now);
            return;
        }

        _watchedGil?.Invoke();
        _watchedGil = null;
        if (_makesWay)
        {
            GiveWay(_entry!);
            return;
        }

        bool ok = _roundReached && _stop == null;
        GoalRound round = _round!;
        string? missing = null;
        if (ok && round.Proof is { } proof)
        {
            _proofBy ??= now + ProofWait;
            if (now < _nextProof)
                return;

            _nextProof = now + ProofEvery;
            missing = proof();
            if (missing != null && now < _proofBy)
                return;
            ok = missing == null;
        }

        if (!ok && _stop?.Reason == TooLong && round.GotSome?.Invoke() == true)
            ok = true;
        if (!ok)
            _logger.LogWarning("Round '{Label}' didn't work: {Reason}; last tasks: {Tasks}; {Notes}", round.Label,
                missing ?? _stop?.Detail ?? _stop?.Reason ?? "cut short", string.Join(" > ", _questController.RecentTasks), _notes);
        if (round.IsExtra)
        {
            round.Ended?.Invoke(ok);
            _tests.NoteExtra(round.Label, ok ? null : missing ?? _stop?.Detail ?? _stop?.Reason ?? _L("It was cut short, or you were defeated"), now);
            if (!ok)
                _runLog.Add(ERunEvent.Problem, _LF("{0}: {1}", round.Label, missing ?? _stop?.Detail ?? _stop?.Reason ?? _L("It didn't work, carrying on")));
            Next(now + Settle);
            return;
        }

        round.Ended?.Invoke(ok);
        if (!_levelingForStory)
            _times.Note(WorkTimes.RoundOf(_entry!.Goal), ok ? round.Count() : 0, now - _roundStart);
        if (!ok && round.IsTrial && !_isTest)
        {
            // There are other ways, and this one isn't tried again soon.
            _runLog.Add(ERunEvent.Problem, _LF("{0}: {1}", round.Label, missing ?? _stop?.Detail ?? _stop?.Reason ?? _L("It didn't work, carrying on")));
            Next(now + Settle);
            return;
        }

        if (!ok)
        {
            Fail(_entry!, missing != null ? _LF("{0}: {1}", round.Label, missing) : _stop?.Detail ?? _stop?.Reason ?? _L("It was cut short, or you were defeated"));
            return;
        }

        int count = round.Count();
        Progress!.Succeeded(_entry!, _levelingForStory ? 0 : count, proven: !round.IsStep && (round.Proof != null || count > 0));
        if (!round.IsStep && (round.Proof != null || count > 0))
            _trackRecord.Note(_entry!.Goal.Kind, problem: null, now);
        if (_isTest && !round.IsStep && !_levelingForStory)
            Conclude(_entry!, ETestResult.Worked, round.Label);
        else
            Next(now + Settle);
    }

    // A test tries each goal only once.
    private void Conclude(Entry entry, ETestResult result, string? note)
    {
        _tests.Note(entry.Goal.Kind, result, note, DateTime.Now);
        _runLog.Add(result == ETestResult.Failed ? ERunEvent.Problem : result == ETestResult.Worked ? ERunEvent.Done : ERunEvent.Skipped,
            _LF("{0}: {1}", GoalNames.Of(entry.Goal), note ?? _L("Done")));
        PlanProgress.Finish(entry, note);
        Progress!.NoteWork();
        _runKeeper.Forget();
        Next(DateTime.Now + Settle);
    }

    // Ran: it was at work, so the end of a time limit without anything to show for it is a failure.
    internal static ETestResult ResultOf(int count, bool ran, bool outOfTime) =>
        count > 0 || ran && !outOfTime ? ETestResult.Worked : outOfTime ? ETestResult.Failed : ETestResult.NotNow;

    private bool Loops => _configuration.Plan.Loop && !_isTest;

    // How long ago the whole plan should have ended.
    private TimeSpan PlanOvertime(DateTime now) => !_isTest && _configuration.Plan.StopAfterHours is > 0 and var hours
        ? now - _startedAt - TimeSpan.FromHours(hours)
        : TimeSpan.Zero;

    private void WatchQuests(DateTime now)
    {
        Entry entry = _entry!;
        if (_questController.AutomationType != EAutomationType.Manual)
        {
            // Nothing else looks after a run of a single quest.
            if (_round?.IsDone != null)
            {
                WatchStandstill(now);
                return;
            }

            if (entry.Goal.Kind is not (EGoal.Story or EGoal.Dailies))
                return;
            TimeSpan over = PlanOvertime(now);
            if (entry.Goal.Minutes > 0 && entry.Worked - TimeSpan.FromMinutes(entry.Goal.Minutes) is var goalOver && goalOver > over)
                over = goalOver;
            if (over <= TimeSpan.Zero)
                return;
            _questController.StopAfterCurrentQuest = true;
            if (over > FinishQuestTime)
                _questController.StopForPass("Plan time limit");
            return;
        }

        if (NeedsLevelForDuty(entry, now) is { } dutyLevel)
        {
            _runKeeper.Forget();
            StoryNeedsLevel(entry, dutyLevel);
            return;
        }

        if (_runKeeper.AwaitsDuty && PlanOvertime(now) > TimeSpan.Zero)
            _runKeeper.Forget();
        if (_isTest && entry.IsLimitReached)
            _runKeeper.Forget();
        if (_runKeeper.IsWaiting)
            return;

        StopEventArgs? stop = _stop;
        if (_makesWay || _stopsForWay && !entry.IsLimitReached && IsStopCondition(stop?.Kind, stop?.Reason))
        {
            GiveWay(entry);
            return;
        }

        if (_round?.IsDone is { } isDone)
        {
            bool ok = isDone();
            if (!ok && IsStopCondition(stop?.Kind, stop?.Reason))
            {
                // The other jobs of a group still have something to do.
                if (entry.Goal.Jobs != EJobGroup.None && !_isTest)
                {
                    _round.Ended?.Invoke(ok);
                    _runLog.Add(ERunEvent.Skipped, _LF("{0}: {1}", _round.Label, _L("Reached your stop condition")));
                    Next(now + Settle);
                    return;
                }

                Done(entry, _L("Reached your stop condition"), until: null);
                return;
            }

            _round.Ended?.Invoke(ok);
            _times.Note(WorkTimes.RoundOf(entry.Goal), ok ? _round.Count() : 0, now - _roundStart);
            if (ok)
            {
                Progress!.Succeeded(entry, _round.Count());
                _trackRecord.Note(entry.Goal.Kind, problem: null, now);
                if (_isTest)
                    Conclude(entry, ETestResult.Worked, _round.Label);
                else
                    Next(now + Settle);
            }
            else if (_round.IsTrial && !_isTest)
                // The run log already says what was wrong with the route.
                Next(now + Settle);
            else
                Fail(entry, _LF("{0}: {1}", _round.Label, stop?.Detail ?? stop?.Reason ?? _L("It stopped")));
            return;
        }

        if (entry.IsLimitReached || PlanOvertime(now) > TimeSpan.Zero)
            Done(entry, _L("Done"), until: null);
        else if (stop == null || stop.Kind != QuestController.FinishedReason)
            Fail(entry, stop?.Detail ?? stop?.Reason ?? _L("It stopped"));
        else if (entry.Goal.Kind == EGoal.Dailies)
            Done(entry, _L("Done for today"), GameResets.DailyLocal);
        else if (_stopPolicy is { StoryNeedsLevel: true, NeededLevel: { } level } && stop.Reason is QuestController.LevelTooHighReason or QuestController.NoQuestReason)
            StoryNeedsLevel(entry, level);
        else if (stop.Reason == QuestController.NoQuestReason && SetAsideQuests.Failed.Count > 0 && !_isTest)
        {
            PlanProgress.Hold(entry, now + SkippedQuestsWait, _LF("{0} quests failed and get another try later", SetAsideQuests.Failed.Count));
            _runLog.Add(ERunEvent.Waiting, _LF("{0} is on hold: {1}", GoalNames.Of(entry.Goal), entry.Note ?? ""));
            Next(now + Settle);
        }
        else if (stop.Reason == QuestController.NoQuestReason && _groupDuty.Waiting is { } duty && HasOther(entry, now))
        {
            _awaitsDuty = entry;
            PlanProgress.Hold(entry, now + SkippedQuestsWait, _LF("Waiting for you to run '{0}'", duty));
            _runLog.Add(ERunEvent.Waiting, _LF("{0} is on hold: {1}", GoalNames.Of(entry.Goal), entry.Note ?? ""));
            Next(now + Settle);
        }
        // The story comes first; it may only wait for a moment.
        else if (_stopPolicy.NeededLevel is { } other && stop.Reason is QuestController.LevelTooHighReason or QuestController.NoQuestReason)
            StoryNeedsLevel(entry, other);
        else if (stop.Reason == QuestController.NoQuestReason && !_isTest && _storyAhead.Look() is { First: { } first } ahead)
        {
            // The story isn't over. Another goal, or some time, may bring what is missing.
            PlanProgress.Block(entry, now + SkippedQuestsWait, ahead.Quests == 0 && ahead.Stop is { } why ? why : _LF("'{0}' can't go on yet", first));
            _logger.LogInformation("No quests left, although the story goes on with {Quest}: {Note}", first, entry.Note);
            _runLog.Add(ERunEvent.Waiting, _LF("{0} is on hold: {1}", GoalNames.Of(entry.Goal), entry.Note ?? ""));
            Next(now + Settle);
        }
        else
            Done(entry, stop.Reason == QuestController.NoQuestReason ? _L("No quests left") : _L("Reached your stop condition"), until: null);
    }

    // The next duty of the story was refused for the player's level, and trying it again doesn't change that.
    private int? NeedsLevelForDuty(Entry entry, DateTime now) =>
        entry.Goal.Kind == EGoal.Story && _stop is { } stop && stop.Kind != QuestController.FinishedReason && !_makesWay && !_stopsForWay &&
        !_isTest && _configuration.Plan.LevelForStory && !entry.IsLimitReached && PlanOvertime(now) <= TimeSpan.Zero &&
        _stopPolicy.NeededLevel is { } level && _leveling.Check(StoryJob, level).State != GoalCheck.EState.Done
            ? level
            : null;

    private bool HasOther(Entry entry, DateTime now) =>
        Progress?.HasOther(entry, now, x => _runners.ContainsKey(x.Kind) && Check(x).IsSoon(now)) == true;

    private void StoryNeedsLevel(Entry entry, int level)
    {
        _stopPolicy.NeededLevel = null;
        if (!_configuration.Plan.LevelForStory || _isTest)
        {
            Done(entry, _LF("The next quest needs level {0}", level), until: null);
            return;
        }

        // Another job's quest, which no leveling of this one helps.
        if (_leveling.Check(StoryJob, level).State == GoalCheck.EState.Done)
        {
            Fail(entry, _LF("The next quest needs level {0} on another job", level));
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
        _blockedSince = null;
        // Armed for this run only.
        _questController.StopAfterCurrentQuest = false;
    }

    private void Done(Entry entry, string? note, DateTime? until)
    {
        if (_isTest)
        {
            bool outOfTime = entry.Goal.Minutes > 0 && entry.Worked >= TimeSpan.FromMinutes(entry.Goal.Minutes);
            Conclude(entry, ResultOf(entry.Count, ran: _phase == EPhase.Quests && entry.Goal.Kind == EGoal.Dailies, outOfTime),
                outOfTime && entry.Count == 0 ? _L("It took too long") : note);
            return;
        }

        _runLog.Add(ERunEvent.Done, _LF("{0}: {1}", GoalNames.Of(entry.Goal), note ?? _L("Done")));
        // Without a repeat a goal that comes back tomorrow would keep the plan from ending.
        // Done for today isn't a failure either, and may be the last thing for hours.
        if (_phase == EPhase.Quests || until != null && Loops)
            Progress!.NoteWork();
        if (until is { } at && Loops)
            PlanProgress.FinishUntil(entry, at, note);
        else
            PlanProgress.Finish(entry, note);
        if (entry.Count > 0)
            Progress!.Unblock();
        if (entry is { Count: > 0, IsLimitReached: false })
            _times.Note(WorkTimes.WholeOf(entry.Goal), 1, entry.Worked);
        Next(DateTime.Now + (_phase == EPhase.Choosing ? Quick : Settle));
    }

    private void Fail(Entry entry, string reason)
    {
        if (_isTest)
        {
            _logger.LogWarning("Test of {Goal} failed: {Reason}", entry.Goal.Kind, reason);
            Conclude(entry, ETestResult.Failed, reason);
            return;
        }

        bool held = Progress!.Failed(entry, DateTime.Now, reason, holdNow: _stop?.Reason == TooLong);
        _logger.LogWarning("Plan goal {Goal} failed: {Reason}", entry.Goal.Kind, reason);
        _trackRecord.Note(entry.Goal.Kind, reason, DateTime.Now);
        _runLog.Add(held ? ERunEvent.Skipped : ERunEvent.Problem, held
            ? _LF("{0} keeps failing, trying again at {1}: {2}", GoalNames.Of(entry.Goal), entry.NotBefore!.Value.ToString("t", CultureInfo.CurrentCulture), reason)
            : _LF("{0}: {1}", GoalNames.Of(entry.Goal), reason));
        // Only the same goal needs a break.
        Next(DateTime.Now + (Progress.Next(DateTime.Now) == entry ? RetryWait : Settle));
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
        // What the player wants done after a run isn't meant for tests.
        if (_isTest)
            return;
        if (finished)
            _save.Clear();
        _stopPolicy.Apply(text, wasAutomatic: true, finished);
    }

    private void End(string text, ERunEvent logAs, bool interrupted = false)
    {
        Save(interrupted);
        _phase = EPhase.Idle;
        _operations.Ignored = null;
        _blocker = null;
        _entry = null;
        _round = null;
        _stop = null;
        _logger.LogInformation("Plan ended: {Text}", text);
        _runLog.Add(logAs, text);
        _chatGui.Print(text, CommandHandler.MessageTag, CommandHandler.TagColor);
    }

    private void PrintError(string text) => _chatGui.PrintError(text, CommandHandler.MessageTag, CommandHandler.TagColor);
}
