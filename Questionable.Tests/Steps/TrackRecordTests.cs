// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Planning;
using Questionable.Controller.Recovery;
using Questionable.Model.Questing;
using Xunit;
using Tally = Questionable.Controller.Recovery.TrackRecord.Tally;

namespace Questionable.Tests.Steps;

public sealed class TrackRecordTests
{
    private static readonly DateTime Now = new(2026, 1, 1);

    [Theory]
    [InlineData(1, 1, "a", false)]
    [InlineData(1, 21, "a", true)]
    [InlineData(2, 21, "a", false)]
    [InlineData(2, 1, "b", true)]
    public void FailedRoute_WaitsForRepair(int failed, int hours, string route, bool expected) =>
        Assert.Equal(expected, TrackRecord.MayTry(new Tally("Quest", 0, failed, Now, "x", "a", IsNew: true), route, Now.AddHours(hours)));

    [Fact]
    public void RepairedRoute_StartsOver()
    {
        Dictionary<string, Tally> tallies = [];
        TrackRecord.Note(tallies, "1", "Quest", "stuck", Now, "a", isNew: true);
        TrackRecord.Note(tallies, "1", "Quest", "stuck", Now, "a", isNew: true);
        Assert.Equal(2, tallies["1"].Failed);

        TrackRecord.Note(tallies, "1", "Quest", null, Now, "b", isNew: true);
        Assert.Equal((1, 0, null), (tallies["1"].Worked, tallies["1"].Failed, tallies["1"].Problem));
    }

    [Fact]
    public void Goals_ShowInReport()
    {
        TrackRecord record = new(file: null, NullLogger<TrackRecord>.Instance);
        record.Note(EGoal.Leves, null, Now);
        record.Note(EGoal.Leves, "no leves here", Now);
        Assert.Equal(["goal Leves: 1 worked, 1 failed, 2026-01-01 00:00: no leves here"], record.Describe());
    }

    [Theory]
    [InlineData("Made from the game's own data and not tried in the game yet.", true)]
    [InlineData("Talk to him twice", false)]
    [InlineData(null, false)]
    public void NewRoute_KnownByComment(string? comment, bool expected) =>
        Assert.Equal(expected, TrackRecord.IsNewRoute(new QuestRoot { Comment = comment }));

    [Theory]
    [InlineData(3, 1, "sequence 3, step 1, Interact 1006385")]
    [InlineData(3, 255, "sequence 3, after the last step")]
    public void Place_NamesTheStep(byte sequence, int step, string expected) =>
        Assert.Equal(expected, RouteCheck.PlaceOf(sequence, step, new QuestStep { InteractionType = EInteractionType.Interact, DataId = 1006385 }));
}
