// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Shared;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class OutOfReachTests
{
    private static readonly DateTime Now = new(2026, 12, 28, 20, 0, 0, DateTimeKind.Local);

    [Fact]
    public void Item_IsLeftOutForAWhile()
    {
        ulong character = 1;
        OutOfReach items = new(() => character);
        items.Add(4554, Now);
        Assert.True(items.Contains(4554, Now));
        Assert.False(items.Contains(4553, Now));
        Assert.False(items.Contains(4554, Now + OutOfReach.KeepFor));

        character = 2;
        Assert.False(items.Contains(4554, Now));
    }

    [Fact]
    public void MissingRoute_IsRecognized()
    {
        Assert.True(Purchase.LacksRoute("No MappingTheRealm route was found to T622 (The Azim Steppe) <541.8037, -19.50563, 318.4735>."));
        Assert.False(Purchase.LacksRoute("Insufficient Gil for X-Potion."));
        Assert.False(Purchase.LacksRoute(null));
    }
}
