using System.Numerics;
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.Controller.Recovery;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class ShownBookTests
{
    private const string Spot = "132/0/1,2,3";

    private static ShownBook Create(string? file = null) => new(file, questRegistry: null, NullLogger<ShownBook>.Instance);

    [Fact]
    public void Way_IsForgottenAfterTwoFailures()
    {
        ShownBook book = Create();
        book.LearnWay(Spot, [new(1, 2, 3)]);
        book.NoteWay(Spot, worked: false);
        book.NoteWay(Spot, worked: true);
        book.NoteWay(Spot, worked: false);
        Assert.NotNull(book.WayTo(Spot));
        book.NoteWay(Spot, worked: false);
        Assert.Null(book.WayTo(Spot));
    }

    [Fact]
    public void Notes_SurviveARestart()
    {
        string file = Path.Combine(Path.GetTempPath(), Path.GetRandomFileName());
        try
        {
            Create(file).LearnWay(Spot, [new(1, 2, 3, Jump: true), new(4, 5, 6)]);
            Assert.Equal([new(1, 2, 3, Jump: true), new(4, 5, 6)], Create(file).WayTo(Spot)!.Points);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Fact]
    public void FailedStep_GetsItsRouteBack()
    {
        ShownBook book = Create();
        QuestId quest = new(1);
        QuestStep step = new(EInteractionType.WaitForManualProgress, null, new Vector3(1, 1, 1), 132);
        book.LearnStep(quest, 2, 0, step, 1000, new(5, 5, 5), 133);
        Assert.Equal((EInteractionType.Interact, 1000u, 133u), (step.InteractionType, step.DataId, step.TerritoryId));

        // Shown again, and still knows what it was at first.
        book.LearnStep(quest, 2, 0, step, 1001, new(6, 6, 6), 133);
        Assert.Equal(1001u, step.DataId);
        Assert.True(book.ForgetStep(quest, 2, 0, step));
        Assert.Equal((EInteractionType.WaitForManualProgress, null, new Vector3(1, 1, 1), 132u), (step.InteractionType, step.DataId, step.Position, step.TerritoryId));
        Assert.False(book.ForgetStep(quest, 2, 0, step));
    }

    [Fact]
    public void ChangedRoute_StaysAsItIs()
    {
        ShownStep shown = new(EInteractionType.Interact, 1, null, 132, 1000, new(5, 5, 5), 133);
        QuestStep step = new(EInteractionType.Interact, 2, null, 132);
        Assert.False(shown.Apply(step));
        Assert.Equal(2u, step.DataId);
    }

    [Theory]
    [InlineData(0, 0)]
    [InlineData(5, 1)]
    [InlineData(7, 2)]
    [InlineData(8, 3)]
    [InlineData(30, -1)]
    public void Way_IsJoinedAtTheNearestPoint(float x, int expected) =>
        Assert.Equal(expected, new ShownWay([new(0, 0, 0), new(4, 0, 0), new(9, 0, 0)]).Join(new(x, 0, 0)));
}
