using Questionable.Controller.Steps.Common;
using Questionable.Domain;
using FFXIVClientStructs.FFXIV.Application.Network.WorkDefinitions;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class StepProgressTests
{
    [Fact]
    public void NoProgress_IsNotDone() => Assert.False(StepProgress.IsDone(null, 1, []));

    [Theory]
    [InlineData(1, false)]
    [InlineData(2, true)]
    public void NextSequence_IsDone(byte sequence, bool expected) =>
        Assert.Equal(expected, StepProgress.IsDone(new(new QuestWork { QuestId = 500, Sequence = sequence }), 1, []));
}
