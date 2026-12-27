// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class XpRatesTests
{
    private static readonly XpRates.Key Key = new(1, 2, JobLeveling.EWay.Fates);

    [Fact]
    public void ShortTry_SaysNothingYet()
    {
        XpRates rates = new();
        rates.Note(Key, 50, 1000, TimeSpan.FromMinutes(6));
        Assert.Null(rates.PerHour(Key, 50));
        rates.Note(Key, 51, 2000, TimeSpan.FromMinutes(6));
        Assert.Equal(15000, rates.PerHour(Key, 51)!.Value, 1);
    }

    [Fact]
    public void OldLevels_AreForgotten()
    {
        XpRates rates = new();
        rates.Note(Key, 50, 1000, TimeSpan.FromMinutes(30));
        Assert.NotNull(rates.PerHour(Key, 53));
        Assert.Null(rates.PerHour(Key, 54));
        rates.Note(Key, 54, 500, TimeSpan.FromMinutes(30));
        Assert.Equal(1000, rates.PerHour(Key, 54)!.Value, 1);
    }
}
