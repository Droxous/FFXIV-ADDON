// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.RegularExpressions;

namespace Questionable;

// Takes over the settings of the plugin this one is a fork of, once, without touching the originals.
internal static partial class ConfigImport
{
    internal const string OriginalPlugin = "Questionable";

    // Saved type names carry the plugin's assembly: "Questionable.Configuration, Questionable".
    [GeneratedRegex(@"(?<=[\w\]\+]), Questionable(?=[""\],])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 5000)]
    private static partial Regex AssemblyRegex { get; }

    internal static string Convert(string json, string assembly) => AssemblyRegex.Replace(json, $", {assembly}");

    internal static bool Run(FileInfo target, string assembly)
    {
        if (target.Exists || target.DirectoryName is not { } folder)
            return false;

        string original = Path.Combine(folder, OriginalPlugin + ".json");
        if (!File.Exists(original))
            return false;

        File.WriteAllText(target.FullName, Convert(File.ReadAllText(original), assembly));
        target.Refresh();
        return true;
    }
}
