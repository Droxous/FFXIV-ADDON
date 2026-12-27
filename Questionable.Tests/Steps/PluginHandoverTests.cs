// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller;
using Xunit;
using EStep = Questionable.Controller.PluginHandover.EStep;

namespace Questionable.Tests.Steps;

public sealed class PluginHandoverTests
{
    private static readonly DateTime Start = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Local);
    private static readonly TimeSpan Second = TimeSpan.FromSeconds(1);

    [Fact]
    public void Handover_TurnsOffBeforeOn()
    {
        PluginHandover handover = new("A", "B", Start);

        Assert.Equal(EStep.TurnOff, handover.Next(offLoaded: true, onLoaded: false, answers: true, Start));
        Assert.Equal(EStep.Wait, handover.Next(offLoaded: true, onLoaded: false, answers: true, Start + Second));
        DateTime off = Start + 2 * Second;
        Assert.Equal(EStep.Wait, handover.Next(offLoaded: false, onLoaded: false, answers: false, off));
        Assert.Equal(EStep.TurnOn, handover.Next(offLoaded: false, onLoaded: false, answers: false, off + PluginHandover.CleanUp));
        Assert.Equal(EStep.Wait, handover.Next(offLoaded: false, onLoaded: false, answers: false, off + PluginHandover.CleanUp + Second));
    }

    [Fact]
    public void Answers_HaveToSettle()
    {
        PluginHandover handover = new("A", "B", Start);

        Assert.Equal(EStep.Wait, handover.Next(offLoaded: false, onLoaded: true, answers: false, Start));
        Assert.Equal(EStep.Wait, handover.Next(offLoaded: false, onLoaded: true, answers: true, Start + Second));
        Assert.Equal(EStep.Wait, handover.Next(offLoaded: false, onLoaded: true, answers: false, Start + 2 * Second));
        Assert.Equal(EStep.Wait, handover.Next(offLoaded: false, onLoaded: true, answers: true, Start + 3 * Second));
        Assert.Equal(EStep.Done, handover.Next(offLoaded: false, onLoaded: true, answers: true, Start + 3 * Second + PluginHandover.Settle));
    }

    [Fact]
    public void NoAnswer_FailsAfterLimit() => Assert.Equal(EStep.Failed,
        new PluginHandover("A", "B", Start).Next(offLoaded: false, onLoaded: true, answers: false, Start + PluginHandover.Limit + Second));
}
