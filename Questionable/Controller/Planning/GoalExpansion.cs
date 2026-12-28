// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// Limits a goal to what one expansion added.
internal static class GoalExpansion
{
    public static IReadOnlyList<EExpansionVersion> All { get; } =
        [.. Enum.GetValues<EExpansionVersion>().Where(x => x <= EExpansionVersion.Dawntrail)];

    // 0 stands for all of them, so that goals saved before this existed keep their meaning.
    public static int ToSetting(EExpansionVersion expansion) => (int)expansion + 1;

    public static bool Fits(PlanGoal goal, EExpansionVersion expansion) => goal.Expansion == 0 || goal.Expansion == ToSetting(expansion);

    public static string NameOf(EExpansionVersion expansion) => _T<Lumina.Excel.Sheets.ExVersion>((uint)expansion);

    public static string? NameOf(PlanGoal goal) => goal.Expansion == 0 ? null : NameOf((EExpansionVersion)(goal.Expansion - 1));
}
