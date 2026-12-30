using System.Text.Json;
using Dalamud.Plugin.Ipc;
using Dalamud.Plugin.Ipc.Exceptions;

namespace Questionable.External;

// JunkAway sells by the player's own rules at an open shop. Up to 1.2 it had only a command for that and no calls.
[RegisterSingleton]
internal sealed class JunkAwayAccess(IDalamudPluginInterface pluginInterface, ILogger<JunkAwayAccess> logger)
{
    internal const string PluginName = "JunkAway";
    internal const string SellCommand = "/junkaway sell";
    internal const string StopCommand = "/junkaway stop";
    private static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(10);

    // JunkAway's own numbers, except for the first.
    internal enum EAnswer
    {
        Missing = -1,
        Started = 0,
        NothingToSell = 1,
        Busy = 2,
        NotReady = 3,
        NotPossible = 4,
        NeedsPlayer = 5,
    }

    internal enum ESale
    {
        None = 0,
        Running = 1,
        Done = 3,
        Failed = 4,
        Stopped = 5,
    }

    private readonly ICallGateSubscriber<(int, string)> _sell = pluginInterface.GetIpcSubscriber<(int, string)>("JunkAway.Sell");
    private readonly ICallGateSubscriber<(int, int, string)> _preview = pluginInterface.GetIpcSubscriber<(int, int, string)>("JunkAway.PreviewSale");
    private readonly ICallGateSubscriber<(int, int, int, int, string)> _status = pluginInterface.GetIpcSubscriber<(int, int, int, int, string)>("JunkAway.GetStatus");
    private readonly ICallGateSubscriber<uint[], bool> _keep = pluginInterface.GetIpcSubscriber<uint[], bool>("JunkAway.KeepItems");
    private readonly ICallGateSubscriber<bool> _stop = pluginInterface.GetIpcSubscriber<bool>("JunkAway.Stop");

    private DateTime _nextRead;
    private bool _mayAsk;

    public static bool IsInstalled => Ipc.IsPluginLoaded(PluginName);

    // It sells without a question that nobody would answer.
    public bool SellsAlone
    {
        get
        {
            if (!IsInstalled)
                return false;

            DateTime now = DateTime.Now;
            if (now < _nextRead)
                return _mayAsk;

            _nextRead = now + ReadEvery;
            return _mayAsk = AllowsSelling(Read());
        }
    }

    // What a sale would find right now, before the way to a vendor. JunkAway can tell since 1.5.
    public (EAnswer Answer, string Message) Preview()
    {
        try
        {
            (int answer, _, string message) = _preview.InvokeFunc();
            return ((EAnswer)answer, message);
        }
        catch (Exception e)
        {
            if (!IpcInvoke.IsMissing(e))
                logger.LogDebug(e, "Couldn't ask JunkAway what it would sell");
            return (EAnswer.Missing, "");
        }
    }

    // It doesn't sell these for the next 10 minutes. False: JunkAway can't do that, which it learned in 1.7.
    public bool Keep(uint[] items)
    {
        try
        {
            return _keep.InvokeFunc(items);
        }
        catch (Exception e)
        {
            if (!IpcInvoke.IsMissing(e))
                logger.LogDebug(e, "Couldn't tell JunkAway what to keep");
            return false;
        }
    }

    public (EAnswer Answer, string Message) Sell()
    {
        try
        {
            (int answer, string message) = _sell.InvokeFunc();
            return ((EAnswer)answer, message);
        }
        catch (IpcNotReadyError)
        {
            return (EAnswer.Missing, "");
        }
    }

    // Gone in the middle of a sale counts as failed.
    public (ESale State, int Sold, string Message) LastSale
    {
        get
        {
            (int state, int sold, _, _, string message) =
                IpcInvoke.SafeFunc(_status.InvokeFunc, ((int)ESale.Failed, 0, 0, 0, "JunkAway doesn't answer"), logger, "Couldn't ask JunkAway about its sale");
            return ((ESale)state, sold, message);
        }
    }

    public void Stop() => IpcInvoke.SafeFunc(_stop.InvokeFunc, false, logger, "Couldn't stop JunkAway");

    // Without a file it still has its first settings, where it only practices.
    internal static bool AllowsSelling(string? settings)
    {
        try
        {
            if (settings == null)
                return false;

            using JsonDocument json = JsonDocument.Parse(settings);
            return json.RootElement.ValueKind == JsonValueKind.Object && IsOff(json.RootElement, "PracticeMode") && IsOff(json.RootElement, "ConfirmRuns");
        }
        catch (JsonException)
        {
            // It's being written right now.
            return false;
        }
    }

    private static bool IsOff(JsonElement settings, string name) =>
        settings.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.False;

    private string? Read()
    {
        try
        {
            string path = Path.Combine(pluginInterface.ConfigFile.DirectoryName ?? "", PluginName + ".json");
            return File.Exists(path) ? File.ReadAllText(path) : null;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogDebug(e, "Couldn't read JunkAway's settings");
            return null;
        }
    }
}
