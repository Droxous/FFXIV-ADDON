using Questionable.Controller.Steps.Interactions;
using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class AutoDutyProviderTests
{
    [Theory]
    [InlineData(nameof(Duty.Mode.Support), "True")]
    [InlineData(nameof(Duty.Mode.NoviceHall), "False")]
    public void PlaylistMode_StillSetsDutyMode(string modeName, string waitsForCompletion)
    {
        using var fixture = new ExternalOperationFixture();
        var settings = new Dictionary<string, string>
        {
            ["Meta.Unsynced"] = "True",
            ["Meta.AutoDutyModeEnum"] = "Playlist",
            ["Meta.DutyModeEnum"] = "None",
            ["DutyConfig.AutoExitDuty"] = "False",
            ["DutyConfig.OnlyExitWhenDutyDone"] = waitsForCompletion == "True" ? "False" : "True",
            ["DutyConfig.LootTreasure"] = "False",
            ["DutyConfig.LootBossTreasureOnly"] = "True",
        };
        Set(fixture.AutoDuty, nameof(AutoDutyIpc.GetConfig), new Func<string, string>(key =>
            key == "Meta.DutyModeEnum" && settings["Meta.AutoDutyModeEnum"] == "Playlist" ? "Trust" : settings[key]));
        Set(fixture.AutoDuty, nameof(AutoDutyIpc.SetConfig), new Action<string, object>((key, value) => settings[key] = (string)value));

        fixture.Provider<AutoDutyProvider>().ApplySettings(Enum.Parse<Duty.Mode>(modeName), loot: true);

        Assert.Equal(modeName, settings["Meta.DutyModeEnum"]);
        Assert.Equal(waitsForCompletion, settings["DutyConfig.OnlyExitWhenDutyDone"]);
    }

    // Tireless Duty 0.6 answers with nothing for what it doesn't know.
    [Fact]
    public void MissingExitSetting_StillStarts()
    {
        using var fixture = new ExternalOperationFixture();
        var settings = new Dictionary<string, string>
        {
            ["Meta.Unsynced"] = "False",
            ["Meta.AutoDutyModeEnum"] = "Looping",
            ["Meta.DutyModeEnum"] = "Regular",
            ["DutyConfig.AutoExitDuty"] = "True",
            ["DutyConfig.LootTreasure"] = "True",
            ["DutyConfig.LootBossTreasureOnly"] = "False",
        };
        Set(fixture.AutoDuty, nameof(AutoDutyIpc.GetConfig), new Func<string, string>(key => settings.GetValueOrDefault(key, "")));
        Set(fixture.AutoDuty, nameof(AutoDutyIpc.SetConfig), new Action<string, object>((key, value) => settings[key] = (string)value));

        fixture.Provider<AutoDutyProvider>().ApplySettings(Duty.Mode.Support, loot: true);

        Assert.Equal("Support", settings["Meta.DutyModeEnum"]);
        Assert.Equal(6, settings.Count);
    }

    private static void Set(AutoDutyIpc ipc, string name, object value) =>
        typeof(AutoDutyIpc).GetProperty(name)!.SetValue(ipc, value);
}
