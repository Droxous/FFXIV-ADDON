// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.Json;

namespace Questionable.Controller.Recovery;

// Notes that outlive the game. Losing them is a pity, but never stops a run.
internal static class JsonStore
{
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    public static T Load<T>(string? file, ILogger logger) where T : class, new()
    {
        try
        {
            if (file != null && File.Exists(file))
                return JsonSerializer.Deserialize<T>(File.ReadAllText(file), Json) ?? new();
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Couldn't read {File}, starting over", Path.GetFileName(file));
        }

        return new();
    }

    public static void Save<T>(string? file, T value, ILogger logger)
    {
        if (file == null)
            return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            File.WriteAllText(file, JsonSerializer.Serialize(value, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            logger.LogWarning(e, "Couldn't save {File}", Path.GetFileName(file));
        }
    }
}
