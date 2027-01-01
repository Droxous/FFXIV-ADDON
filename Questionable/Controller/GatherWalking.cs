using Dalamud.Game.ClientState.Objects.Enums;
using Questionable.External;

namespace Questionable.Controller;

// Without vnavmesh, Gather & Chill skips every walk and stands still. So it's turned on while something is gathered.
[RegisterSingleton]
internal sealed class GatherWalking : IDisposable
{
    internal static readonly TimeSpan TurnOnLimit = TimeSpan.FromSeconds(60);
    internal static readonly TimeSpan StandingLimit = TimeSpan.FromSeconds(90);
    private static readonly TimeSpan GiveBackAfter = TimeSpan.FromMinutes(2);

    private readonly VnavmeshIpc _vnavmesh;
    private readonly GatheringState _operation;
    private readonly IObjectTable _objectTable;
    private readonly ICommandManager _commandManager;
    private readonly IFramework _framework;
    private readonly IChatGui _chatGui;
    private readonly ILogger<GatherWalking> _logger;
    private DateTime? _askedAt;
    private DateTime? _idleSince;
    private bool _turnedOn;
    private Vector3 _stoodAt;
    private DateTime _standsSince;

    public GatherWalking(VnavmeshIpc vnavmesh, GatheringState operation, IObjectTable objectTable, ICommandManager commandManager,
        IFramework framework, IChatGui chatGui, ILogger<GatherWalking> logger)
    {
        _vnavmesh = vnavmesh;
        _operation = operation;
        _objectTable = objectTable;
        _commandManager = commandManager;
        _framework = framework;
        _chatGui = chatGui;
        _logger = logger;
        _framework.Update += Update;
    }

    public float? MapProgress => _vnavmesh.MapProgress;
    public bool LacksPlugin => !_vnavmesh.IsInstalled;

    internal static LocalText LacksPluginText =>
        _LE("Gather & Chill doesn't walk without the plugin vnavmesh. Install vnavmesh too; Questionable turns it on while gathering.");

    // Asked again until it says yes.
    public bool IsReady()
    {
        _idleSince = null;
        if (_vnavmesh.IsLoaded() || !_vnavmesh.IsInstalled)
        {
            _askedAt = null;
            _standsSince = DateTime.Now;
            return true;
        }

        if (_askedAt is not { } askedAt)
        {
            _askedAt = DateTime.Now;
            _turnedOn = true;
            _logger.LogInformation("Turning on vnavmesh for Gather & Chill");
            _chatGui.Print(_L("Turning on vnavmesh while gathering, because Gather & Chill doesn't walk without it. It's turned off again afterwards."),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            _commandManager.ProcessCommand($"/xlenableplugintemp \"{_vnavmesh.InternalName}\"");
            return false;
        }

        if (DateTime.Now - askedAt < TurnOnLimit)
            return false;

        _askedAt = null;
        throw new TaskException(_LE("Couldn't turn on vnavmesh, and Gather & Chill doesn't walk without it. Turn it on in the plugin installer."));
    }

    // Nothing says that a walk was skipped.
    public bool StandsStill()
    {
        if (_vnavmesh.IsLoaded() || _objectTable[0] is not { } player)
            return false;

        if (Vector3.Distance(player.Position, _stoodAt) > 1 || IsAtNode(player.Position))
        {
            _stoodAt = player.Position;
            _standsSince = DateTime.Now;
        }

        return DateTime.Now - _standsSince > StandingLimit;
    }

    // It waits there for enough GP.
    private bool IsAtNode(Vector3 position) =>
        _objectTable.Any(x => x is { ObjectKind: ObjectKind.GatheringPoint, IsTargetable: true } && Vector3.Distance(x.Position, position) < 10);

    private void Update(IFramework framework)
    {
        if (!_turnedOn || !EzThrottler.Throttle("GatherWalking", 1000))
            return;

        // The run was stopped while it waited.
        if (DateTime.Now - _askedAt > TurnOnLimit * 2)
            _askedAt = null;

        if (_operation.HasOperation || _askedAt != null || _vnavmesh.IsWalking)
        {
            _idleSince = null;
            return;
        }

        _idleSince ??= DateTime.Now;
        if (DateTime.Now - _idleSince < GiveBackAfter)
            return;

        _turnedOn = false;
        _idleSince = null;
        if (!_vnavmesh.IsLoaded())
            return;

        _logger.LogInformation("Turning vnavmesh off again");
        _commandManager.ProcessCommand($"/xldisableplugintemp \"{_vnavmesh.InternalName}\"");
    }

    public void Dispose() => _framework.Update -= Update;
}
