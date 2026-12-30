namespace Questionable.Controller.Planning;

// What a goal still has to do, told without starting anything. Work: how much of what WorkTimes measures.
internal sealed record GoalOutlook(string? Text = null, string? Stop = null)
{
    public IReadOnlyList<(string Key, double Amount)> Work { get; init; } = [];
}
