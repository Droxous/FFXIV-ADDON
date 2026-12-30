using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class PluginRivalsTests
{
    [Fact]
    public void SameJob_Clashes()
    {
        PluginRivals.Clash clash = Assert.Single(PluginRivals.Find(["TirelessBoss", "BossModReborn", "WrathCombo"]));
        Assert.Equal(PluginRivals.EJob.Calls, clash.Job);
        Assert.Equal(["TirelessBoss", "BossModReborn"], clash.Plugins);
        Assert.Equal(PluginRivals.EJob.Fights, Assert.Single(PluginRivals.Find(["WrathCombo", "RotationSolver"])).Job);
    }

    [Fact]
    public void DifferentJobs_AreFine() =>
        Assert.Empty(PluginRivals.Find(["TirelessBoss", "TirelessNavigation", "TirelessDuty", "WrathCombo"]));
}
