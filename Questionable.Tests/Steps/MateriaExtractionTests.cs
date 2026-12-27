// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Steps.Activities;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class MateriaExtractionTests
{
    [Theory]
    [InlineData(10_000, 1, true)]
    [InlineData(9_999, 1, false)]
    [InlineData(10_000, 0, false)]
    public void IsBonded_NeedsFullBondAndMateria(ushort spiritbond, byte materializeType, bool expected) =>
        Assert.Equal(expected, MateriaExtraction.IsBonded(spiritbond, materializeType));
}
