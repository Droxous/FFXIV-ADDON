// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Recovery;
using Questionable.Controller.Steps.Activities;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller;

// WahTools looks for MappingTheRealm by name and doesn't walk with Tireless Navigation, so the original runs while Feesh fishes.
[RegisterSingleton]
internal sealed class NavigationSwap : IDisposable
{
    internal const string Original = "MappingTheRealm";
    internal const string Fork = Brand.NavigationPlugin;
    private const string WahTools = "WahTools";
    private static readonly TimeSpan GiveBackAfter = TimeSpan.FromSeconds(30);
    // Whoever asked may be gone by the time it's switched back.
    private static readonly TimeSpan FailureKept = PluginHandover.Limit * 2;

    private readonly QuestController _questController;
    private readonly MovementController _movement;
    private readonly MappingTheRealmIpc _mappingTheRealm;
    private readonly WallMemory _walls;
    private readonly FeeshIpc _feesh;
    private readonly Configuration _configuration;
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly ICommandManager _commandManager;
    private readonly IFramework _framework;
    private readonly IChatGui _chatGui;
    private readonly ILogger<NavigationSwap> _logger;
    private PluginHandover? _handover;
    private DateTime? _idleSince;
    private DateTime? _failedAt;

    public NavigationSwap(QuestController questController, MovementController movement, MappingTheRealmIpc mappingTheRealm,
        WallMemory walls, FeeshIpc feesh, Configuration configuration, IDalamudPluginInterface pluginInterface, ICommandManager commandManager,
        IFramework framework, IChatGui chatGui, ILogger<NavigationSwap> logger)
    {
        _questController = questController;
        _movement = movement;
        _mappingTheRealm = mappingTheRealm;
        _walls = walls;
        _feesh = feesh;
        _configuration = configuration;
        _pluginInterface = pluginInterface;
        _commandManager = commandManager;
        _framework = framework;
        _chatGui = chatGui;
        _logger = logger;
        _questController.HoldsNextTask = HoldsNextTask;
        _framework.Update += Update;
    }

    // Turned on and off for this game session only, so a reload still owes the switch back.
    private bool IsSwapped => IsSwappedIn(_configuration);

    private static bool IsSwappedIn(Configuration configuration) => configuration.NavigationSwappedIn == Environment.ProcessId;

    // The original only counts while it fishes.
    internal static bool HasNavigation(IEnumerable<IExposedPlugin> plugins, Configuration configuration) =>
        IsSwappedIn(configuration) || plugins.Any(x => x.InternalName == Fork && x.IsLoaded);

    // Feesh can't walk, and nothing can be done about it from here.
    public bool LacksOriginal => IsLoaded(WahTools) && IsLoaded(Fork) && !IsInstalled(Original);

    internal static LocalText LacksOriginalText =>
        _LE("WahTools doesn't walk with Tireless Navigation. Install the original MappingTheRealm too and turn it off in the plugin installer; Questionable switches to it while fishing.");

    // Asked again until it says yes.
    public bool IsReadyToFish()
    {
        if (_handover != null)
            return false;

        DateTime? failedAt = _failedAt;
        _failedAt = null;
        if (DateTime.Now - failedAt < FailureKept)
            throw new TaskException(_LE("Couldn't switch to the original MappingTheRealm for fishing. Check that both navigation plugins load, and that neither is in several collections."));

        if (!NeedsOriginal(IsLoaded(WahTools), IsLoaded(Fork), IsInstalled(Original), IsLoaded(Original)))
            return true;

        _chatGui.Print(_L("Switching to the original MappingTheRealm while fishing, because WahTools doesn't walk with Tireless Navigation. It's switched back afterwards."),
            CommandHandler.MessageTag, CommandHandler.TagColor);
        Remember(Environment.ProcessId);
        Begin(Fork, Original);
        return false;
    }

    internal static bool NeedsOriginal(bool fishes, bool forkLoaded, bool originalInstalled, bool originalLoaded) =>
        fishes && forkLoaded && originalInstalled && !originalLoaded;

    // Whatever comes next may walk. More fishing keeps the original.
    private bool HoldsNextTask(IEnumerable<ITask> tasks)
    {
        if (_handover != null)
            return true;
        if (!IsSwapped || !GivesBack(tasks))
            return false;

        GiveBack();
        return _handover != null;
    }

    internal static bool GivesBack(IEnumerable<ITask> tasks)
    {
        List<ITask> left = [.. tasks];
        return left.Count > 0 && !left.Exists(x => x is Fish.Task or OceanStep.Task);
    }

    private void Update(IFramework framework)
    {
        if (!EzThrottler.Throttle("NavigationSwap", 250))
            return;

        if (_handover is { } handover)
        {
            GoOn(handover);
            return;
        }

        // The player may go on fishing without a run.
        if (!IsSwapped || _questController.IsRunning || _feesh.GetBusy() == true || _mappingTheRealm.IsBusy())
        {
            _idleSince = null;
            return;
        }

        _idleSince ??= DateTime.Now;
        if (DateTime.Now - _idleSince >= GiveBackAfter)
            GiveBack();
    }

    private void GiveBack()
    {
        _idleSince = null;
        // The player may have done it already.
        if (IsLoaded(Fork) || !IsInstalled(Fork))
            Remember(0);
        else
            Begin(Original, Fork);
    }

    private void Begin(string off, string on)
    {
        _logger.LogInformation("Switching from {Off} to {On}", off, on);
        // The route would end with an error.
        _movement.Stop();
        _handover = new(off, on, DateTime.Now);
    }

    private void GoOn(PluginHandover handover)
    {
        switch (handover.Next(IsLoaded(handover.Off), IsLoaded(handover.On), _mappingTheRealm.IsReady(), DateTime.Now))
        {
            case PluginHandover.EStep.TurnOff:
                _commandManager.ProcessCommand($"/xldisableplugintemp \"{handover.Off}\"");
                break;
            case PluginHandover.EStep.TurnOn:
                _commandManager.ProcessCommand($"/xlenableplugintemp \"{handover.On}\"");
                break;
            case PluginHandover.EStep.Done:
                _logger.LogInformation("Switched to {On}", handover.On);
                End(handover);
                break;
            case PluginHandover.EStep.Failed:
                _logger.LogWarning("Couldn't switch from {Off} (loaded: {OffLoaded}) to {On} (loaded: {OnLoaded})", handover.Off,
                    IsLoaded(handover.Off), handover.On, IsLoaded(handover.On));
                End(handover);
                if (handover.On == Original)
                {
                    _failedAt = DateTime.Now;
                    GiveBack();
                }
                else
                    _chatGui.PrintError(_L("Tireless Navigation didn't come back on after fishing. Turn it on in the plugin installer."),
                        CommandHandler.MessageTag, CommandHandler.TagColor);
                break;
        }
    }

    private void End(PluginHandover handover)
    {
        _handover = null;
        // They went with the plugin that is off now.
        _walls.Forget();
        if (handover.On == Fork)
            Remember(0);
    }

    private bool IsLoaded(string internalName) => _pluginInterface.InstalledPlugins.Any(x => x.InternalName == internalName && x.IsLoaded);

    private bool IsInstalled(string internalName) => _pluginInterface.InstalledPlugins.Any(x => x.InternalName == internalName);

    private void Remember(int processId)
    {
        _configuration.NavigationSwappedIn = processId;
        _pluginInterface.SavePluginConfig(_configuration);
    }

    public void Dispose()
    {
        _framework.Update -= Update;
        _questController.HoldsNextTask = null;
    }
}
