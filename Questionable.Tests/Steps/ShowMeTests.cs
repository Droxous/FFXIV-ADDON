using Questionable.Controller.Recovery;
using Questionable.Model.Questing;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class ShowMeTests
{
    private static ShowMe.Use Use(uint id) => new(id, default, 132, []);

    private static QuestStep Step(EInteractionType type, uint? id) => new(type, id, null, 132);

    [Theory]
    [InlineData(EInteractionType.Interact, new uint[] { 9 }, 9u)]
    [InlineData(EInteractionType.Interact, new uint[] { 8, 9 }, 9u)]
    // The route was right, so only the way there was the trouble.
    [InlineData(EInteractionType.Interact, new uint[] { 1, 9 }, null)]
    // That one is another step.
    [InlineData(EInteractionType.Interact, new uint[] { 2 }, null)]
    [InlineData(EInteractionType.Interact, new uint[0], null)]
    [InlineData(EInteractionType.WaitForManualProgress, new uint[] { 9, 9 }, 9u)]
    [InlineData(EInteractionType.WaitForManualProgress, new uint[] { 8, 9 }, null)]
    [InlineData(EInteractionType.Emote, new uint[] { 9 }, null)]
    public void OtherTarget_IsOnlyLearnedWhenClear(EInteractionType type, uint[] used, uint? expected)
    {
        QuestStep step = Step(type, 1);
        Assert.Equal(expected, ShowMe.FindOther([step, Step(EInteractionType.Interact, 2)], step, [.. used.Select(Use)])?.DataId);
    }
}
