using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class ArtisanIpcTests
{
    [Theory]
    [InlineData(false, false, true)]
    [InlineData(true, false, false)]
    [InlineData(false, true, false)]
    public void LeftoverStop_ClearedOutsideDuties(bool inDutyOrQueue, bool artisanWorking, bool expected) =>
        Assert.Equal(expected, ArtisanIpc.IsLeftoverStop(inDutyOrQueue, artisanWorking));

    [Theory]
    [InlineData(true, false, true)]
    [InlineData(true, true, false)]
    [InlineData(false, false, false)]
    public void OpenSynthesis_IsFinishedFirst(bool crafting, bool preparing, bool expected) =>
        Assert.Equal(expected, ArtisanIpc.IsMakingItem(crafting, preparing));
}
