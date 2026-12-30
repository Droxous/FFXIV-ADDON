using System.Text.Json;

namespace Questionable.External;

// JunkAway sells by the player's own rules. It has no calls for other plugins, only a command that works at an open shop.
[RegisterSingleton]
internal sealed class JunkAwayAccess(IDalamudPluginInterface pluginInterface, ILogger<JunkAwayAccess> logger)
{
    internal const string PluginName = "JunkAway";
    internal const string SellCommand = "/junkaway sell";
    private static readonly TimeSpan ReadEvery = TimeSpan.FromSeconds(10);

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
