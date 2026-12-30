using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class OwnPluginListTests
{
    [Fact]
    public void List_GivesNamesAndVersions()
    {
        const string json = """[{"InternalName":"TirelessDuty","Name":"Tireless Duty","AssemblyVersion":"0.3.0.0"},{"InternalName":"Odd","AssemblyVersion":"soon"},{"Name":"Nothing"},5]""";
        Assert.Equal([new OwnPluginList.Entry("TirelessDuty", "Tireless Duty", new(0, 3, 0, 0)), new OwnPluginList.Entry("Odd", "Odd", null)],
            OwnPluginList.Parse(json));
        Assert.Empty(OwnPluginList.Parse("{}"));
    }
}
