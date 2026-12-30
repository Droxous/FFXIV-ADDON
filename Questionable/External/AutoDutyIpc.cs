using Questionable.Controller.Steps.Interactions;

namespace Questionable.External;

[RegisterSingleton]
internal sealed class AutoDutyIpc : Ipc, IDisposable
{
    [EzIPC] public Func<uint, bool> ContentHasPath { get; private set; } = null!;
    [EzIPC] public Func<bool> IsStopped { get; private set; } = null!;
    [EzIPC] public Action Stop { get; private set; } = null!;
    [EzIPC] public Func<string, string> GetConfig { get; private set; } = null!;
    [EzIPC] public Action<string, object> SetConfig { get; private set; } = null!;
    [EzIPC] public Action<string, bool> PluginConfig { get; private set; } = null!;
    [EzIPC] public Action<string, uint, int, bool> RunForPlugin { get; private set; } = null!;

    private readonly EzIPCDisposalToken[] _disposalTokens;

    public AutoDutyIpc() => _disposalTokens = EzIPC.Init(this, InternalName, SafeWrapper.None);

    internal const string PluginName = "AutoDuty";

    // Tireless Duty answers AutoDuty's IPC names, but not while AutoDuty is installed, even if that is off.
    internal static string? FindLoaded(IEnumerable<IExposedPlugin> plugins)
    {
        IExposedPlugin[] all = [.. plugins];
        if (all.Any(x => x.InternalName == PluginName))
            return all.Any(x => x.InternalName == PluginName && x.IsLoaded) ? PluginName : null;
        return all.Any(x => x.InternalName == Brand.DutyPlugin && x.IsLoaded) ? Brand.DutyPlugin : null;
    }

    public static string? LoadedPlugin => FindLoaded(Svc.PluginInterface.InstalledPlugins);
    public static bool UsesTirelessDuty => LoadedPlugin == Brand.DutyPlugin;
    public override bool IsLoaded() => LoadedPlugin != null;

    public override string InternalName => PluginName;
    public override bool IsReady() => GetStopped() != null;

    public bool IsAvailable()
    {
        try
        {
            IsStopped();
            return true;
        }
        catch (Exception e) when (IpcInvoke.IsMissing(e))
        {
            return false;
        }
        catch (Exception)
        {
            // A failed read doesn't prove AutoDuty is idle.
            return true;
        }
    }

    public bool? GetStopped()
    {
        try { return IsStopped(); }
        catch (Exception) { return null; }
    }

    public void Dispose() => DisposeAll(_disposalTokens);
}

[RegisterSingleton]
internal sealed class AutoDutyProvider : PluginOperationProvider, IDisposable
{
    private const string ProfileName = "Questionable";
    private readonly AutoDutyIpc _ipc;
    private readonly Configuration _configuration;
    private readonly TerritoryData _territoryData;
    private readonly ILogger<AutoDutyProvider> _logger;
    private readonly IClientState _clientState;
    private readonly ICondition _condition;
    private readonly IDutyState _dutyState;
    private readonly MappingTheRealmIpc _mappingTheRealm;
    private readonly TirelessDutyIpc _tirelessDuty;
    private readonly IDutyState.DutyCompletedDelegate _dutyCompleted;
    private bool _loggedSwitchBackFailure;

    public AutoDutyProvider(AutoDutyIpc ipc, Configuration configuration, TerritoryData territoryData,
        ILogger<AutoDutyProvider> logger, AutoDutyState operation, IClientState clientState,
        ICondition condition, IDutyState dutyState, MappingTheRealmIpc mappingTheRealm, TirelessDutyIpc tirelessDuty) : base(operation)
    {
        _ipc = ipc;
        _configuration = configuration;
        _territoryData = territoryData;
        _logger = logger;
        Operation = operation;
        _clientState = clientState;
        _condition = condition;
        _dutyState = dutyState;
        _mappingTheRealm = mappingTheRealm;
        _tirelessDuty = tirelessDuty;
        _dutyCompleted = _ =>
        {
            if (_clientState.IsLoggedIn)
                Operation.ObserveDutyCompleted(_clientState.TerritoryType);
        };
        _dutyState.DutyCompleted += _dutyCompleted;
    }

    public AutoDutyState Operation { get; }

    public override int Order => 500;
    public override string Name => "AutoDuty";
    protected override string CancelLabel => "AutoDuty";

    protected override bool MatchesExecutor(ITaskExecutor? executor) => executor is Duty.StartAutoDutyExecutor;
    protected override void CancelWork() => CancelRun();
    protected override void ObserveIdle() => PollOperation();

    public override bool HandlesPlayerDeath(ITaskExecutor? executor) => HandlesExecutor(executor);

    public override bool MayBeMovingCharacter() => _ipc.IsAvailable() && _ipc.GetStopped() != true;

    public override OperationStatusView? GetStatusView()
    {
        if (!HasOperation)
            return null;

        return new(Operation.BlockReason ?? _L("Running a duty with AutoDuty"),
            Operation.NeedsConfirmation
                ? new OperationRecoveryView(_L("I stopped AutoDuty"), Operation.CanConfirmIdle,
                    [_L("Stop AutoDuty and leave its duty or queue before confirming. Movement and temporary settings must be settled. Confirmation does not restart questing.")],
                    Detail: Operation.Message)
                : null);
    }

    public override OperationPill? GetTitleBarPill() => null;

    public override string? GetStartBlockReason() =>
        MayBeMovingCharacter()
            ? _L("AutoDuty is busy or its status is unavailable. Finish its current work before starting questing.")
            : null;

    public bool CanRunDuty(DutyOptions? dutyOptions) =>
        dutyOptions is { ContentFinderConditionId: > 0 } &&
        _configuration.Duties.RunInstancedContentWithAutoDuty &&
        !_configuration.Duties.BlacklistedDutyCfcIds.Contains(dutyOptions.ContentFinderConditionId) &&
        (dutyOptions.Enabled || _configuration.Duties.WhitelistedDutyCfcIds.Contains(dutyOptions.ContentFinderConditionId)) &&
        HasPath(dutyOptions.ContentFinderConditionId);

    private readonly Dictionary<uint, (long At, bool HasPath)> _paths = [];

    public bool HasPath(uint cfcId)
    {
        if (FindContent(cfcId) is not { } data)
            return false;

        // The duty lists ask for every duty on each frame.
        long now = Environment.TickCount64;
        if (_paths.TryGetValue(cfcId, out var known) && now - known.At < 5000)
            return known.HasPath;

        bool hasPath = IpcInvoke.SafeFunc(() => _ipc.ContentHasPath(data.TerritoryId), false,
            _logger, "Unable to query AutoDuty for path in territory {TerritoryType}", data.TerritoryId);
        _paths[cfcId] = (now, hasPath);
        return hasPath;
    }

    // Queues with real players and waits for them.
    public bool TakesPlayers => _configuration.Duties.RunInstancedContentWithAutoDuty && _tirelessDuty.IsLoaded();

    // Why Tireless Duty can't start it now. AutoDuty doesn't tell.
    public string? FindProblem(uint cfcId, Duty.Mode mode) =>
        WayOf(mode) is { } way && _tirelessDuty.IsLoaded() ? _tirelessDuty.FindProblem(cfcId, way) : null;

    public bool CanRunLesson(uint cfcId) =>
        _configuration.Duties.RunInstancedContentWithAutoDuty && _tirelessDuty.IsReady() && FindProblem(cfcId, Duty.Mode.NoviceHall) == null;

    // Why the last run ended.
    public string? StopReason => _tirelessDuty.IsLoaded() ? _tirelessDuty.Status : null;

    internal static int? WayOf(Duty.Mode mode) => mode switch
    {
        Duty.Mode.Support => TirelessDutyIpc.Support,
        Duty.Mode.Regular => TirelessDutyIpc.Unrestricted,
        Duty.Mode.NoviceHall => TirelessDutyIpc.Lesson,
        Duty.Mode.Players => TirelessDutyIpc.Players,
        _ => null,
    };

    // AutoDuty's calls have no name for these.
    private bool RunsDirectly(Duty.Mode mode) => mode is Duty.Mode.NoviceHall or Duty.Mode.Players && _tirelessDuty.IsLoaded();

    private TerritoryData.CfcData? FindContent(uint cfcId) =>
        _territoryData.TryGetCfc(cfcId, out var data) ? data : null;

    public void StartDuty(uint cfcId, Duty.Mode dutyMode, bool pathEnabled = true, bool loot = true)
    {
        if (HasOperation)
            throw new TaskException(Operation.Block!.Value);
        bool direct = RunsDirectly(dutyMode);
        if (dutyMode == Duty.Mode.Players && !direct)
            throw new NeedsPlayerException(_LE("Only {0} can queue with real players, and it isn't loaded.", Brand.Duty));
        // A lesson has no path of its own.
        if (!(direct && dutyMode == Duty.Mode.NoviceHall) && !CanRunDuty(new DutyOptions { ContentFinderConditionId = cfcId, Enabled = pathEnabled }))
            throw new NeedsPlayerException(_LE("AutoDuty is disabled or this duty is excluded or unsupported."));
        var data = FindContent(cfcId) ?? throw new TaskException(_LE("Unknown ContentFinderConditionId {0}", cfcId));
        if (_ipc.GetStopped() != true)
            throw new TaskException(_LE("AutoDuty is busy or unavailable; finish its current work first."));
        var game = ReadGameState();
        if (!game.Available || !game.Idle || game.InQueue || game.Loading || game.InDuty)
            throw new TaskException(_LE("Can't start AutoDuty while you're in combat, in a duty or queue, or moving."));

        if (FindProblem(cfcId, dutyMode) is { } problem)
            throw new TaskException(_LE("{0} can't start '{1}': {2}", Brand.Duty, data.Name, problem));

        Guid id = Operation.BeginRequest(data.TerritoryId, exitIsDone: dutyMode == Duty.Mode.NoviceHall);
        _loggedSwitchBackFailure = false;
        if (direct)
        {
            StartDirectly(id, data, WayOf(dutyMode)!.Value);
            return;
        }

        try
        {
            // Before SetConfig, so it writes to our profile.
            _ipc.PluginConfig(ProfileName, true);
        }
        catch (Exception e) when (IpcInvoke.IsMissing(e))
        {
            Operation.RejectRequest(id);
            throw new NeedsPlayerException(_LE("Update AutoDuty: this version can't run duties in a separate Questionable profile."), e);
        }
        catch (Exception e)
        {
            Operation.RequireConfirmation(_LE("AutoDuty configuration failed; its profile will be switched back while idle"));
            throw new TaskException(_LE("Unable to run content with AutoDuty: {0}", e.Message), e);
        }

        try
        {
            ApplySettings(dutyMode, loot);
            if (_ipc.GetStopped() != true)
            {
                Operation.RequireConfirmation(_LE("AutoDuty started something else during setup; check it before restarting"));
                throw new TaskException(_LE("AutoDuty became busy during configuration."));
            }
            Operation.MarkRunRequested();
            _ipc.RunForPlugin(ProfileName, data.TerritoryId, 1, true);
            PollOperation();
        }
        catch (Exception e)
        {
            // Nothing was started, so there is nothing to wait for or confirm.
            if (!Operation.RunRequested && _ipc.GetStopped() == true && SwitchProfileBack())
            {
                Operation.RejectRequest(id);
                throw new TaskException(_LE("Unable to run content with AutoDuty: {0}", e.Message), e);
            }

            Operation.RequireConfirmation(Operation.RunRequested
                ? _LE("AutoDuty may not have started the duty; check it before restarting")
                : _LE("AutoDuty configuration failed; its profile will be switched back while idle"));
            throw new TaskException(_LE("Unable to run content with AutoDuty: {0}", e.Message), e);
        }
    }

    private void StartDirectly(Guid id, TerritoryData.CfcData duty, int way)
    {
        string refusal;
        try
        {
            refusal = _tirelessDuty.Run(duty.Id, way, 1);
        }
        catch (Exception e)
        {
            Operation.RequireConfirmation(_LE("AutoDuty may not have started the duty; check it before restarting"));
            throw new TaskException(_LE("Unable to run content with AutoDuty: {0}", e.Message), e);
        }

        if (refusal is { Length: > 0 })
        {
            Operation.RejectRequest(id);
            throw new TaskException(_LE("{0} can't start '{1}': {2}", Brand.Duty, duty.Name, refusal));
        }

        Operation.MarkRunRequested();
        PollOperation();
    }

    protected override void PollOperation()
    {
        if (!HasOperation)
            return;
        // One that was unloaded in the middle of a run won't finish it.
        Operation.Observe(_ipc.GetStopped() ?? (_ipc.IsLoaded() ? null : true), ReadGameState());
        if (Operation.IsLeftBehind)
        {
            _logger.LogWarning("AutoDuty still runs long after the duty, stopping it");
            SendStop();
        }

        if (!Operation.CanSwitchProfileBack)
            return;
        if (SwitchProfileBack())
        {
            Operation.ProfileSwitchedBack();
            Operation.FinishIfSettled();
        }
    }

    public void CancelRun()
    {
        if (!HasOperation)
            return;
        PollOperation();
        SendStop();
    }

    private void SendStop()
    {
        if (!Operation.BeginStop())
            return;
        try
        {
            // Stop is global, so only send it while our run owns AutoDuty.
            _ipc.Stop();
        }
        catch (Exception e)
        {
            Operation.RequireConfirmation(_LE("AutoDuty stop request failed; stopping is not confirmed"));
            _logger.LogWarning(e, "Unable to confirm the AutoDuty stop request");
        }
    }

    private AutoDutyGameState GameState() => new(_clientState.IsLoggedIn, _clientState.TerritoryType,
        _condition[ConditionFlag.InDutyQueue],
        _condition[ConditionFlag.BetweenAreas] || _condition[ConditionFlag.BetweenAreas51],
        _condition[ConditionFlag.BoundByDuty],
        !_condition[ConditionFlag.InCombat] && !_condition[ConditionFlag.Casting] &&
        !_condition[ConditionFlag.Occupied] && !_condition[ConditionFlag.OccupiedInCutSceneEvent] &&
        !_condition[ConditionFlag.WatchingCutscene] && !_condition[ConditionFlag.Unconscious]);

    private AutoDutyGameState ReadGameState()
    {
        try
        {
            var state = GameState();
            return _mappingTheRealm.GetPathing() is { } pathing && _mappingTheRealm.GetMoving() is { } moving && _mappingTheRealm.GetPathfinding() is { } planning
                ? state with { Idle = state.Idle && !pathing && !moving && !planning }
                : default;
        }
        catch (Exception)
        {
            return default;
        }
    }

    internal void ApplySettings(Duty.Mode dutyMode, bool loot)
    {
        ApplySetting("Meta.Unsynced", (dutyMode == Duty.Mode.Regular).ToString());
        // First, as AutoDuty reads back the playlist's duty mode while it's on Playlist.
        if (_ipc.GetConfig("Meta.AutoDutyModeEnum") is { Length: > 0 })
            ApplySetting("Meta.AutoDutyModeEnum", "Looping");
        ApplySetting("Meta.DutyModeEnum", dutyMode.ToString());
        ApplySetting("DutyConfig.AutoExitDuty", "True");
        // The Hall of the Novice never reports that it's complete.
        // Tireless Duty 0.6 always waits for the end and has no setting for it.
        if (_ipc.GetConfig("DutyConfig.OnlyExitWhenDutyDone") is { Length: > 0 })
            ApplySetting("DutyConfig.OnlyExitWhenDutyDone", (dutyMode != Duty.Mode.NoviceHall).ToString());
        ApplySetting("DutyConfig.LootTreasure", loot.ToString());
        ApplySetting("DutyConfig.LootBossTreasureOnly", "False");
    }

    // Every write saves the profile to disk, and an unknown key reads back empty.
    private void ApplySetting(string key, string value)
    {
        string current = _ipc.GetConfig(key) ?? string.Empty;
        if (current.Length == 0)
            throw new InvalidOperationException($"Update AutoDuty: it doesn't support {key}.");

        if (Matches(current, value))
            return;
        _ipc.SetConfig(key, value);
        if (!Matches(_ipc.GetConfig(key), value))
            throw new InvalidOperationException($"AutoDuty did not apply {key}.");
    }

    private static bool Matches(string? actual, string expected) =>
        string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase);

    // A run AutoDuty refuses leaves our profile on.
    private bool SwitchProfileBack()
    {
        try
        {
            if (_ipc.IsLoaded())
                _ipc.PluginConfig(ProfileName, false);
            return true;
        }
        catch (Exception e)
        {
            Operation.RequireConfirmation(_LE("AutoDuty didn't switch back from Questionable's profile; this will be retried while idle"));
            if (!_loggedSwitchBackFailure)
            {
                _logger.LogWarning(e, "Unable to switch AutoDuty back from Questionable's profile");
                _loggedSwitchBackFailure = true;
            }
            return false;
        }
    }

    public void Dispose()
    {
        _dutyState.DutyCompleted -= _dutyCompleted;
        if (HasOperation)
            SwitchProfileBack();
    }
}

[RegisterSingleton]
internal sealed class AutoDutyState(TimeProvider? timeProvider = null)
    : PluginOperationState("AutoDuty", () => _LE("running a duty"), timeProvider)
{
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private long _entryWaitSince;
    private long? _stoppingSince;
    private long? _outsideSince;
    private bool _stopAttempted;
    private bool _observedStop;
    private bool _profileSwitchedBack;
    private bool? _stopped;
    private bool _exitIsDone;

    public uint TerritoryId { get; private set; }
    public bool RunRequested { get; private set; }
    public bool ObservedRunning { get; private set; }
    public bool EnteredDuty { get; private set; }
    public bool DutyCompleted { get; private set; }
    // Repairs and the like after the duty take a few minutes at most.
    public bool IsLeftBehind => HasOperation && !IsAbandoned && _outsideSince is { } outside && _clock.GetElapsedTime(outside) >= TimeSpan.FromMinutes(10);
    public bool CanSwitchProfileBack => HasOperation && _stopped == true && IdleSettled &&
        (NeedsConfirmation || _observedStop || !RunRequested);

    // Hall of the Novice exercises may not report a completion.
    public Guid BeginRequest(uint territoryId, bool exitIsDone = false)
    {
        Guid id = base.BeginRequest();
        TerritoryId = territoryId;
        _exitIsDone = exitIsDone;
        RunRequested = ObservedRunning = EnteredDuty = DutyCompleted = false;
        _stopAttempted = _observedStop = _profileSwitchedBack = false;
        _stopped = null;
        _entryWaitSince = _clock.GetTimestamp();
        _stoppingSince = _outsideSince = null;
        return id;
    }

    public void MarkRunRequested() => RunRequested = true;

    public void RequireConfirmation(LocalText message)
    {
        if (Id is not { } id)
            return;
        MarkUncertain(id);
        SetStatus(_profileSwitchedBack ? ExternalOperationStatus.Unknown : ExternalOperationStatus.CancelRequested, message);
    }

    public void ObserveDutyCompleted(uint territoryId)
    {
        if (HasOperation && RunRequested && territoryId == TerritoryId)
            EnteredDuty = DutyCompleted = true;
    }

    public bool BeginStop()
    {
        // One that never got into the duty is still running, so it's told to stop too.
        bool canStop = HasOperation && ObservedRunning && _stopped == false &&
            !_observedStop && !_stopAttempted && !IsFinished;
        Abandon();
        _stoppingSince ??= _clock.GetTimestamp();
        if (canStop)
        {
            _stopAttempted = true;
            if (!NeedsConfirmation)
                SetStatus(ExternalOperationStatus.CancelRequested, _LE("Waiting for AutoDuty to stop"));
        }
        return canStop;
    }

    public void Observe(bool? stopped, AutoDutyGameState game)
    {
        if (!HasOperation || IsFinished)
            return;

        _stopped = stopped;
        if (game.Available && !game.Loading && game.TerritoryId == TerritoryId && RunRequested)
            EnteredDuty = true;
        if (EnteredDuty && stopped == false && game is { Available: true, InQueue: false, Loading: false, InDuty: false } && game.TerritoryId != TerritoryId)
            _outsideSince ??= _clock.GetTimestamp();
        else
            _outsideSince = null;

        if (stopped == null)
            RequireConfirmation(_LE("AutoDuty status was lost; check its work before confirming idle"));

        if (stopped == false && _observedStop)
            RequireConfirmation(_LE("AutoDuty started again after stopping; Questionable didn't start it"));

        if (!NeedsConfirmation)
        {
            if (stopped == false && RunRequested)
            {
                ObservedRunning = true;
                SetStatus(IsAbandoned ? ExternalOperationStatus.CancelRequested : ExternalOperationStatus.Running,
                    EnteredDuty ? _LE("Running duty") : _LE("Waiting to enter duty"));
            }
            else if (stopped == true && ObservedRunning)
            {
                _observedStop = true;
                // A normal stop can be followed by a long cutscene.
                SetStatus(IsAbandoned ? ExternalOperationStatus.CancelRequested : ExternalOperationStatus.Running,
                    _LE("Waiting for duty, movement and profile cleanup"));
            }

            if (game.Available && (game.InQueue || game.Loading))
                _entryWaitSince = _clock.GetTimestamp();
            else if (RunRequested && (!ObservedRunning || !EnteredDuty) &&
                     _clock.GetElapsedTime(_entryWaitSince) >= TimeSpan.FromSeconds(ObservedRunning ? 120 : 15))
                RequireConfirmation(_LE("AutoDuty didn't enter or queue for the duty; it may have refused the run"));

            if (_stoppingSince is { } stopping && _clock.GetElapsedTime(stopping) >= TimeSpan.FromSeconds(15))
                RequireConfirmation(_LE("AutoDuty hasn't confirmed it stopped and left the duty"));
        }

        bool? busy = stopped == null || !game.Available ? null :
            stopped != true || !game.Idle || game.InQueue || game.Loading || game.InDuty || game.TerritoryId == TerritoryId;
        ObserveIdle(busy);
    }

    public void ProfileSwitchedBack()
    {
        _profileSwitchedBack = true;
        if (NeedsConfirmation)
            SetStatus(ExternalOperationStatus.Unknown, Text);
    }

    public void FinishIfSettled()
    {
        if (!_profileSwitchedBack || !CanSwitchProfileBack || NeedsConfirmation)
            return;
        bool done = EnteredDuty && (DutyCompleted || _exitIsDone);
        SetStatus(IsAbandoned ? ExternalOperationStatus.Cancelled :
            done ? ExternalOperationStatus.Succeeded : ExternalOperationStatus.Failed,
            done ? _LE("Duty completed and exited") : _LE("AutoDuty stopped without verified duty completion"));
    }

    private LocalText _text = new("", "");

    // A cleared or newer Message means _text belongs to an earlier status.
    public LocalText Text => _text.Shown == Message ? _text : new(Message, Message);

    private void SetStatus(ExternalOperationStatus status, LocalText message)
    {
        // Repeating a status would reset the idle streak.
        if (Id is { } id && (Status != status || Message != message.Shown))
        {
            _text = message;
            ObserveStatus(id, status, message.Shown);
        }
    }
}

internal readonly record struct AutoDutyGameState(
    bool Available, uint TerritoryId, bool InQueue, bool Loading, bool InDuty, bool Idle);
