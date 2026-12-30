using ECommons.ExcelServices;
using Questionable.Controller.Recovery;
using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Controller.Planning;

// How long things took on this computer, with the travel, the waiting and what failed.
[RegisterSingleton]
internal sealed class WorkTimes
{
    internal sealed record Sum(double Amount, double Minutes);

    internal const string Quest = "Quest";
    // Old times count less and less.
    private const double Keep = 30;

    private readonly string? _file;
    private readonly ILogger<WorkTimes> _logger;
    private readonly Dictionary<string, Sum> _sums;

    public WorkTimes(IDalamudPluginInterface pluginInterface, ILogger<WorkTimes> logger)
        : this(Path.Combine(pluginInterface.GetPluginConfigDirectory(), "work-times.json"), logger)
    {
    }

    internal WorkTimes(string? file, ILogger<WorkTimes> logger)
    {
        _file = file;
        _logger = logger;
        _sums = JsonStore.Load<Dictionary<string, Sum>>(file, logger);
    }

    // One level of a fighter takes another time than one of a crafter.
    internal static string LevelOf(Job job) => JobLeveling.IsGatherer(job) ? "Level:Gather" : job is >= Job.CRP and <= Job.CUL ? "Level:Craft" : job == Job.FSH ? "Level:Fish" : "Level:Fight";

    // One round of the goal's count.
    internal static string RoundOf(PlanGoal goal) => goal.Kind == EGoal.Dungeon ? $"Dungeon:{goal.DutyId}" : goal.Kind.ToString();

    // From its first round until there was nothing left to do.
    internal static string WholeOf(PlanGoal goal) => $"{goal.Kind}:Whole";

    // Amount 0: it brought nothing, which took time as well.
    public void Note(string key, double amount, TimeSpan time)
    {
        if (time <= TimeSpan.Zero || amount < 0)
            return;

        _sums[key] = Add(_sums.GetValueOrDefault(key), amount, time.TotalMinutes);
        JsonStore.Save(_file, _sums, _logger);
    }

    internal static Sum Add(Sum? before, double amount, double minutes)
    {
        Sum sum = new((before?.Amount ?? 0) + amount, (before?.Minutes ?? 0) + minutes);
        return sum.Amount > Keep ? new(Keep, sum.Minutes * Keep / sum.Amount) : sum;
    }

    // Null: not measured yet.
    public TimeSpan? Of(string key, double amount = 1) =>
        _sums.GetValueOrDefault(key) is { Amount: > 0 } sum ? TimeSpan.FromMinutes(sum.Minutes / sum.Amount * amount) : null;
}
