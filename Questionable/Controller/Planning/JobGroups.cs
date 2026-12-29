// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.ExcelServices;

namespace Questionable.Controller.Planning;

// The jobs that one goal can level together.
internal static class JobGroups
{
    // Changing jobs takes a moment, so a crafter or gatherer goes on until it is this far ahead of the lowest one.
    internal const int Band = 5;

    public static IReadOnlyList<EJobGroup> All { get; } = [.. Enum.GetValues<EJobGroup>().Where(x => x != EJobGroup.None)];

    // Blue Mage and Beastmaster can't join the usual ways to level.
    public static bool Includes(EJobGroup group, Job job) => job != Job.ADV && !JobLeveling.IsLimited(job) && group switch
    {
        EJobGroup.All => true,
        EJobGroup.Fighters => !CombatController.CantFight(job),
        EJobGroup.Tanks => FightCare.IsTank(job),
        EJobGroup.Healers => job is Job.CNJ or Job.WHM or Job.SCH or Job.AST or Job.SGE,
        EJobGroup.Melee => job.IsMelee(),
        EJobGroup.Ranged => job.IsPhysicalRanged(),
        EJobGroup.Casters => job.IsCaster(),
        EJobGroup.Professions => CombatController.CantFight(job),
        EJobGroup.Crafters => job is >= Job.CRP and <= Job.CUL,
        EJobGroup.Gatherers => job is >= Job.MIN and <= Job.FSH,
        _ => false,
    };

    public static IEnumerable<Job> Of(EJobGroup group) => Enum.GetValues<Job>().Where(x => Includes(group, x));

    public static string NameOf(EJobGroup group) => group switch
    {
        EJobGroup.All => _L("all jobs and professions"),
        EJobGroup.Fighters => _L("all combat jobs"),
        EJobGroup.Tanks => _L("all tanks"),
        EJobGroup.Healers => _L("all healers"),
        EJobGroup.Melee => _L("all melee jobs"),
        EJobGroup.Ranged => _L("all physical ranged jobs"),
        EJobGroup.Casters => _L("all casters"),
        EJobGroup.Professions => _L("all professions"),
        EJobGroup.Crafters => _L("all crafters"),
        EJobGroup.Gatherers => _L("all gatherers"),
        _ => _L("current job"),
    };

    // At the start of a line.
    public static string TitleOf(EJobGroup group) => NameOf(group) is { Length: > 0 } name ? char.ToUpper(name[0], CultureInfo.CurrentCulture) + name[1..] : string.Empty;

    // Combat jobs one after the other, the furthest one first. Then crafters and gatherers, the lowest one first, so that they
    // stay close together and can make things for each other. The boat doesn't wait.
    internal static IEnumerable<Job> Order(IEnumerable<(Job Job, int Level)> jobs, Job current) => jobs
        .OrderByDescending(x => x.Job == Job.FSH).ThenBy(x => CombatController.CantFight(x.Job)).ThenByDescending(x => CombatController.CantFight(x.Job) ? 0 : x.Level)
        .ThenBy(x => x.Level / Band).ThenByDescending(x => x.Job == current).ThenBy(x => x.Level)
        .Select(x => x.Job);
}
