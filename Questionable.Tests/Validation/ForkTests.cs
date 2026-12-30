using Questionable.Utils;
using Xunit;

namespace Questionable.Tests.Validation;

public sealed class ForkTests : IDisposable
{
    private readonly string _folder = Directory.CreateTempSubdirectory("import").FullName;

    [Theory]
    [InlineData("Questionable needs you here", "Tireless needs you here")]
    [InlineData("Before Questionable's next step", "Before Tireless's next step")]
    [InlineData("https://github.com/PunishXIV/Questionable/issues", "https://github.com/PunishXIV/Questionable/issues")]
    [InlineData("#questionable-issues", "#questionable-issues")]
    [InlineData("MappingTheRealm's setting", "Tireless Navigation's setting")]
    [InlineData("MappingTheRealmの設定", "Tireless Navigationの設定")]
    [InlineData("Turn it on in MappingTheRealm. Or type /mtr groundjumps on.", "Turn it on in Tireless Navigation. Or type /tln groundjumps on.")]
    [InlineData("Install the original MappingTheRealm too", "Install the original MappingTheRealm too")]
    [InlineData("https://github.com/PunishXIV/MappingTheRealm", "https://github.com/PunishXIV/MappingTheRealm")]
    [InlineData("MappingTheRealm.UI", "MappingTheRealm.UI")]
    [InlineData("Nothing here", "Nothing here")]
    public void Apply_RenamesOnlyThePlugin(string text, string expected) => Assert.Equal(expected, Brand.Apply(text));

    [Theory]
    [InlineData("AutoDuty has no path for 'Sastasha'.", "Tireless Duty has no path for 'Sastasha'.")]
    [InlineData("Turn off AutoDuty.", "Turn off Tireless Duty.")]
    [InlineData("Dungeons, instead of the original AutoDuty", "Dungeons, instead of the original AutoDuty")]
    [InlineData("AutoDuty.Stop", "AutoDuty.Stop")]
    [InlineData("Boss Mod's AI and BossMod", "Tireless Boss's AI and Tireless Boss")]
    [InlineData("Boss Mod Reborn and BossModReborn", "Boss Mod Reborn and BossModReborn")]
    [InlineData("Buying needs the Knightshopper plugin.", "Buying needs the Tireless Shopper plugin.")]
    [InlineData("instead of the original Knightshopper", "instead of the original Knightshopper")]
    [InlineData("Wrath Combo is on. Install WrathCombo", "Tireless Combat is on. Install Tireless Combat")]
    [InlineData("Uninstall the original Wrath Combo.", "Uninstall the original Wrath Combo.")]
    public void StandIn_IsCalledByItsName(string text, string expected)
    {
        Assert.Equal(expected, Brand.Apply(text, usesDuty: true, usesBoss: true, usesShopper: true, usesCombat: true));
        Assert.Equal(text, Brand.Apply(text, usesDuty: false, usesBoss: false, usesShopper: false, usesCombat: false));
    }

    [Fact]
    public void Import_PointsTypesAtThisPlugin()
    {
        const string saved = """
            {"$type":"Questionable.Configuration, Questionable","Duties":{"$type":"Questionable.Configuration+DutyConfiguration, Questionable"},
            "Map":{"$type":"System.Collections.Generic.Dictionary`2[[System.UInt32, System.Private.CoreLib],[Questionable.Model.Common.EAlliedSociety, Questionable.Model]], System.Private.CoreLib"},
            "List":{"$type":"System.Collections.Generic.List`1[[Questionable.Configuration+Profile, Questionable]], System.Private.CoreLib"},"Note":"Quests, Questionable and more"}
            """;
        string converted = ConfigImport.Convert(saved, "Tireless");

        Assert.Contains("\"Questionable.Configuration, Tireless\"", converted, StringComparison.Ordinal);
        Assert.Contains("DutyConfiguration, Tireless\"", converted, StringComparison.Ordinal);
        Assert.Contains("[[Questionable.Configuration+Profile, Tireless]]", converted, StringComparison.Ordinal);
        Assert.Contains("EAlliedSociety, Questionable.Model]]", converted, StringComparison.Ordinal);
        Assert.Contains("Quests, Questionable and more", converted, StringComparison.Ordinal);
    }

    [Fact]
    public void Import_OnlyOnFirstStart()
    {
        string original = Path.Combine(_folder, "Questionable.json"), target = Path.Combine(_folder, "Tireless.json");
        Assert.False(ConfigImport.Run(new FileInfo(target), "Tireless"));
        File.WriteAllText(original, "{}");
        Assert.True(ConfigImport.Run(new FileInfo(target), "Tireless"));
        File.WriteAllText(original, "{\"changed\":1}");
        Assert.False(ConfigImport.Run(new FileInfo(target), "Tireless"));
        Assert.Equal("{}", File.ReadAllText(target));
        Assert.True(File.Exists(original));
    }

    public void Dispose() => Directory.Delete(_folder, recursive: true);
}
