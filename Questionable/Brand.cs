// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Text.RegularExpressions;

namespace Questionable;

// The texts and their translations still say Questionable, the plugin this is a fork of.
internal static partial class Brand
{
    internal const string Name = "Tireless";
    internal const string Command = "/tireless";
    internal const string Authors = "Droxous. Built on Questionable by alydev, Kagekazu and contributors";
    internal const string Repository = "https://github.com/Droxous/FFXIV-ADDON";

    // Not in links and channel names.
    [GeneratedRegex(@"(?<![/#\w])Questionable(?![/\w])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OldNameRegex { get; }

    internal static string Apply(string text) =>
        text.Contains("Questionable", StringComparison.Ordinal) ? OldNameRegex.Replace(text, Name) : text;
}
