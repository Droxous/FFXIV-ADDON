// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Dalamud.Game.Gui.Dtr;
using EAutomationType = Questionable.Controller.QuestController.EAutomationType;

namespace Questionable.Windows;

// What is going on, in the game's server info bar, for when the quest window is closed.
[RegisterSingleton]
internal sealed class ServerBarStatus : IDisposable
{
    internal const int MaxLength = 45;
    private static readonly TimeSpan RefreshEvery = TimeSpan.FromSeconds(1);

    private readonly IDtrBar _bar;
    private readonly IFramework _framework;
    private readonly Configuration _configuration;
    private readonly QuestController _questController;
    private readonly Planner _planner;
    private readonly RunKeeper _runKeeper;
    private readonly RunSummary _summary;
    private readonly QuestWindow _questWindow;
    private readonly RunLogWindow _runLogWindow;
    private readonly ILogger<ServerBarStatus> _logger;
    private IDtrBarEntry? _entry;
    private DateTime _nextRefresh;
    private string? _shown;

    public ServerBarStatus(IDtrBar bar, IFramework framework, Configuration configuration, QuestController questController, Planner planner,
        RunKeeper runKeeper, RunSummary summary, QuestWindow questWindow, RunLogWindow runLogWindow, ILogger<ServerBarStatus> logger)
    {
        _bar = bar;
        _framework = framework;
        _configuration = configuration;
        _questController = questController;
        _planner = planner;
        _runKeeper = runKeeper;
        _summary = summary;
        _questWindow = questWindow;
        _runLogWindow = runLogWindow;
        _logger = logger;
        _framework.Update += Update;
    }

    public void Dispose()
    {
        _framework.Update -= Update;
        _entry?.Remove();
    }

    internal static string Shorten(string text) =>
        text.Length <= MaxLength ? text : string.Concat(text.AsSpan(0, MaxLength - 1).TrimEnd(), "…");

    private string? Status =>
        _runKeeper.Status ?? _planner.Status ??
        (_questController.AutomationType != EAutomationType.Manual ? _questController.CurrentQuest?.Quest.Info.Name ?? _L("Looking for a quest") : null);

    private void Update(IFramework framework)
    {
        DateTime now = DateTime.Now;
        if (now < _nextRefresh)
            return;

        _nextRefresh = now + RefreshEvery;
        string? status = _configuration.General.ShowInServerBar ? Status : null;
        if (status == null && _entry == null)
            return;

        try
        {
            _entry ??= CreateEntry();
            _entry.Shown = status != null;
            if (status == null || status == _shown)
                return;

            _shown = status;
            _entry.Text = $"{Brand.Name}: {Shorten(status)}";
            _entry.Tooltip = string.Join('\n', new[] { status, _summary.Text, _L("Click: quest window. Right-click: run log.") }.Where(x => x != null));
        }
        catch (Exception e)
        {
            // Another plugin may hold the same name.
            _logger.LogWarning(e, "Couldn't show the status in the server info bar");
            _nextRefresh = now.AddMinutes(5);
        }
    }

    private IDtrBarEntry CreateEntry()
    {
        IDtrBarEntry entry = _bar.Get(Brand.Name);
        entry.OnClick = click =>
        {
            LWindow window = click.ClickType == MouseClickType.Right ? _runLogWindow : _questWindow;
            window.IsOpenAndUncollapsed = true;
        };
        return entry;
    }
}
