// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System;
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Recovery;
using Questionable.Controller.Steps.Movement;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class TravelMemoryTests
{
    private static readonly DateTime Now = new(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    private readonly TravelMemory _memory = new((string?)null, NullLogger<TravelMemory>.Instance);

    [Fact]
    public void MissingTarget_IsLeftOut()
    {
        _memory.NoteMissing(2, Now);
        Assert.Equal([1u, 3u], _memory.Present([1, 2, 3], Now.AddHours(1)));
        Assert.Equal([1u, 2u, 3u], _memory.Present([1, 2, 3], Now.AddHours(7)));
    }

    [Fact]
    public void AllMissing_TriesThemAgain()
    {
        _memory.NoteMissing(1, Now);
        Assert.Equal([1u], _memory.Present([1], Now));
    }

    [Theory]
    [InlineData("Step 1/1 (Moving, T212 (The Waking Sands)): Reached the approach, but target 1007498 was missing or untargetable after 5 seconds.", 1007498u)]
    [InlineData("Reached the approach, but target 1007499 was missing.", null)]
    [InlineData("No route found.", null)]
    public void MissingTarget_IsReadFromReason(string reason, uint? expected) =>
        Assert.Equal(expected, Travel.Executor.MissingOf([1001000, 1007498], reason));
}
