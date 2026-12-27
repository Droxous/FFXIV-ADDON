// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;
using Xunit;

namespace Questionable.Tests.Planning;

public sealed class GoalRoundTests
{
    [Fact]
    public void Proof_LooksAgainEachTime()
    {
        int kills = 0;
        Func<string?> proof = GoalRound.Need(() => kills > 0, "nothing was killed");
        Assert.Equal("nothing was killed", proof());
        kills++;
        Assert.Null(proof());
    }

    [Fact]
    public void ScreenNotes_KeepTheOrder()
    {
        ScreenNotes notes = new();
        foreach (string window in (string[])["SelectString", "SelectString", "_ToDoList", "ChatLog", "Request", "SelectString"])
            notes.Note(window);
        Assert.Contains("SelectString > Request > SelectString", notes.ToString(), StringComparison.Ordinal);
        notes.Clear();
        Assert.Contains("none", notes.ToString(), StringComparison.Ordinal);
    }
}
