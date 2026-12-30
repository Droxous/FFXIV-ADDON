using System.Text.RegularExpressions;

namespace Questionable;

// The texts and their translations still say Questionable and MappingTheRealm, the plugins that Tireless and Tireless Navigation are based on.
internal static partial class Brand
{
    internal const string Name = "Tireless";
    internal const string Command = "/tireless";
    internal const string Authors = "Droxous. Built on Questionable by alydev, Kagekazu and contributors";
    internal const string Navigation = "Tireless Navigation";
    internal const string NavigationPlugin = "TirelessNavigation";
    internal const string NavigationCommand = "/tln";
    internal const string Boss = "Tireless Boss";
    internal const string BossPlugin = "TirelessBoss";
    internal const string BossCommand = "/tboss";
    internal const string Duty = "Tireless Duty";
    internal const string DutyPlugin = "TirelessDuty";
    internal const string DutyCommand = "/tirelessduty";
    internal const string Shop = "Tireless Shopper";
    internal const string ShopPlugin = "TirelessShopper";
    internal const string ShopCommand = "/tshop";
    internal const string Combat = "Tireless Combat";
    internal const string CombatPlugin = "TirelessCombat";
    internal const string CombatCommand = "/tcombat";
    internal const string PluginList = "https://raw.githubusercontent.com/Droxous/Aethervault/main/repo.json";
    internal const string Repository = "https://github.com/Droxous/FFXIV-ADDON";

    // Not in links and channel names.
    [GeneratedRegex(@"(?<![/#\w])Questionable(?![/\w])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OldNameRegex { get; }

    // Not in links and names of calls, and not where a text means the original. No \w, because Japanese has no space after the name.
    [GeneratedRegex("(?<!original |[/A-Za-z0-9_])MappingTheRealm(?!\\.?[A-Za-z0-9_])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OldNavigationRegex { get; }

    [GeneratedRegex("(?<!original |[/A-Za-z0-9_])AutoDuty(?!\\.?[A-Za-z0-9_])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OldDutyRegex { get; }

    [GeneratedRegex("(?<!original |[/A-Za-z0-9_])Boss ?Mod(?! ?Reborn|\\.?[A-Za-z0-9_])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OldBossRegex { get; }

    [GeneratedRegex("(?<!original |[/A-Za-z0-9_])Knightshopper(?!\\.?[A-Za-z0-9_])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OldShopRegex { get; }

    [GeneratedRegex("(?<!original |[/A-Za-z0-9_])Wrath ?Combo(?!\\.?[A-Za-z0-9_])", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 1000)]
    private static partial Regex OldCombatRegex { get; }

    // Which of them stand in for the plugins that the texts are about.
    internal static bool UsesTirelessDuty { get; set; }
    internal static bool UsesTirelessBoss { get; set; }
    internal static bool UsesTirelessShopper { get; set; }
    internal static bool UsesTirelessCombat { get; set; }

    internal static string Apply(string text) => Apply(text, UsesTirelessDuty, UsesTirelessBoss, UsesTirelessShopper, UsesTirelessCombat);

    internal static string Apply(string text, bool usesDuty, bool usesBoss, bool usesShopper, bool usesCombat)
    {
        if (text.Contains("Questionable", StringComparison.Ordinal))
            text = OldNameRegex.Replace(text, Name);
        if (usesDuty && text.Contains("AutoDuty", StringComparison.Ordinal))
            text = OldDutyRegex.Replace(text, Duty);
        if (usesBoss && text.Contains("Boss", StringComparison.Ordinal))
            text = OldBossRegex.Replace(text, Boss);
        if (usesShopper && text.Contains("Knightshopper", StringComparison.Ordinal))
            text = OldShopRegex.Replace(text, Shop);
        if (usesCombat && text.Contains("Wrath", StringComparison.Ordinal))
            text = OldCombatRegex.Replace(text, Combat);
        return ApplyNavigation(text);
    }

    // Also in the English texts of logs and reports.
    internal static string ApplyNavigation(string text) =>
        text.Contains("MappingTheRealm", StringComparison.Ordinal)
            ? OldNavigationRegex.Replace(text, Navigation).Replace("/mtr ", NavigationCommand + " ", StringComparison.Ordinal)
            : text;
}
