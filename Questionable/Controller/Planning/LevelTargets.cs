// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Up to which level ready-made plans go.
internal static class LevelTargets
{
    private const int Lowest = 50;
    private const int Highest = 100;

    // Where the expansions end. The own highest job comes first, for those who only want the others to catch up.
    public static IReadOnlyList<int> Choices(int ownHighest)
    {
        IEnumerable<int> ends = Enumerable.Range(Lowest / 10, (Highest - Lowest) / 10 + 1).Select(x => x * 10);
        return [.. ends.Prepend(ownHighest).Where(x => x > 1).Distinct()];
    }

    // The next end above the own highest job, as nobody wants 100 right away.
    public static int Suggest(int ownHighest) => Math.Clamp((ownHighest / 10 + 1) * 10, Lowest, Highest);

    public static void Apply(IEnumerable<PlanGoal> goals, int level)
    {
        foreach (PlanGoal goal in goals.Where(x => x.Kind == EGoal.LevelJob))
            goal.Level = level;
    }
}
