// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Recovery;

// Logs the character in again after a disconnect, so a run can go on.
[RegisterSingleton]
internal sealed class Reconnect : IDisposable
{
    private static readonly TimeSpan CheckEvery = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan FirstTry = TimeSpan.FromSeconds(45);
    private static readonly TimeSpan TryEvery = TimeSpan.FromMinutes(4);

    private readonly RunKeeper _runKeeper;
    private readonly Planner _planner;
    private readonly QuestStopPolicy _stopPolicy;
    private readonly LifestreamIpc _lifestream;
    private readonly Configuration _configuration;
    private readonly RunLog _runLog;
    private readonly IClientState _clientState;
    private readonly IFramework _framework;
    private readonly ILogger<Reconnect> _logger;

    private (string Name, string World)? _character;
    private DateTime _nextCheck;
    private DateTime _nextTry;
    private DateTime? _outSince;

    public Reconnect(RunKeeper runKeeper, Planner planner, QuestStopPolicy stopPolicy, LifestreamIpc lifestream,
        Configuration configuration, RunLog runLog, IClientState clientState, IFramework framework,
        ILogger<Reconnect> logger)
    {
        _runKeeper = runKeeper;
        _planner = planner;
        _stopPolicy = stopPolicy;
        _lifestream = lifestream;
        _configuration = configuration;
        _runLog = runLog;
        _clientState = clientState;
        _framework = framework;
        _logger = logger;

        _runKeeper.WaitsForLogin = () => CanWait(DateTime.Now);
        _framework.Update += Update;
    }

    public void Dispose()
    {
        _framework.Update -= Update;
        _runKeeper.WaitsForLogin = null;
    }

    private bool CanWait(DateTime now) =>
        _configuration.Recovery is { Enabled: true, LogBackIn: true } && _character != null && !_stopPolicy.IsEnding &&
        _lifestream.IsLoaded() && !HasGivenUp(_outSince, _configuration.Recovery.GiveUpHours, now);

    internal static bool HasGivenUp(DateTime? outSince, int hours, DateTime now) =>
        now - outSince > TimeSpan.FromHours(Math.Clamp(hours, 1, 24));

    private void Update(IFramework framework)
    {
        DateTime now = DateTime.Now;
        if (now < _nextCheck)
            return;

        _nextCheck = now + CheckEvery;
        if (_clientState.IsLoggedIn)
        {
            if (_outSince != null && Svc.PlayerState.IsLoaded)
            {
                _outSince = null;
                if (_runKeeper.IsWaiting || _planner.IsRunning)
                    _runLog.Add(ERunEvent.Resumed, _L("Logged in again"));
            }

            if (Svc.PlayerState.IsLoaded && Svc.PlayerState.HomeWorld.ValueNullable is { } world)
                _character = (Svc.PlayerState.CharacterName, world.Name.ExtractText());
            return;
        }

        if (!_runKeeper.IsWaiting && !_planner.IsRunning)
        {
            _outSince = null;
            return;
        }

        if (_outSince == null)
        {
            _outSince = now;
            _nextTry = now + FirstTry;
        }

        if (!CanWait(now) || _character is not { } character)
            return;

        CloseError();
        if (now < _nextTry || _lifestream.IsBusy || !_lifestream.IsAtTitleScreen)
            return;

        _nextTry = now + TryEvery;
        _logger.LogInformation("Logging in again after a disconnect");
        _lifestream.ChangeCharacter(character.Name, character.World);
    }

    // "The connection to the server was lost." stays open until someone presses OK.
    private static unsafe void CloseError()
    {
        if (GenericHelpers.TryGetAddonByName<AtkUnitBase>("Dialogue", out var message) && message->IsVisible)
            message->FireCallbackInt(0);
    }
}
