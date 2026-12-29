// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Numerics;
using Genesis;
using Xunit;

namespace Questionable.Tests;

public sealed class TrioTests
{
    private static readonly Trio Look = Trio.Tireless;
    private static readonly Palette Colors = Look.Look.Colors;

    public static TheoryData<string, Vector4> TextColors => new()
    {
        { "text", Colors.Text },
        { "muted", Colors.Muted },
        { "accent", Colors.Accent.Main },
        { "warning", Theme.Warning },
        { "danger", Theme.Danger },
    };

    [Theory]
    [MemberData(nameof(TextColors))]
    public void Text_IsReadable(string name, Vector4 color)
    {
        Assert.True(Trio.Contrast(color, Look.Base) >= 4.5f, name);
        Assert.True(Trio.Contrast(color, Look.Surface) >= 4.5f, name);
    }

    [Fact]
    public void MainButton_IsReadable() => Assert.True(Trio.Contrast(Colors.OnAccent, Colors.Accent.Main) >= 4.5f);
}
