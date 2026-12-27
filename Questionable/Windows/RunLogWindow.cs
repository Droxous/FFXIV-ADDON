// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Windows;

[RegisterSingleton]
internal sealed class RunLogWindow : LWindow
{
    private readonly RunLog _log;
    private readonly RunSummary _summary;
    private bool _problemsOnly;

    internal Func<string>? Report { get; set; }

    public RunLogWindow(RunLog log, RunSummary summary)
        : base(_L("Run Log") + "###QuestionableRunLog")
    {
        _log = log;
        _summary = summary;
        Size = new Vector2(620, 380);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void DrawContent()
    {
        if (_summary.Latest is { } latest)
            DrawSummary(latest);

        if (Report != null && ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.LifeRing, _L("Copy problem report")))
            ImGui.SetClipboardText(Report());
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(_L("Copies this log, where the run got stuck, your plan, changed settings and plugin versions, to paste where you ask for help. Character names are left out."));
        ImGui.SameLine();
        Genesis.Widgets.Check(_L("Problems only"), ref _problemsOnly);
        ImGui.SameLine();
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Copy, _L("Copy")))
            ImGui.SetClipboardText(string.Join(Environment.NewLine, _log.Entries.Select(x => x.Line)));
        ImGui.SameLine();
        if (ImGuiComponentsLocal.CtrlIconButtonWithText(FontAwesomeIcon.Trash, _L("Clear all"), _L("Hold CTRL to enable this button.")))
            _log.Clear();

        if (_log.Entries.Count == 0)
        {
            ImGui.TextDisabled(_L("Nothing yet. Problems, retries and skipped quests show up here."));
            return;
        }

        using ImRaii.TableDisposable table = ImRaii.Table("RunLog", 3,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(_L("When"), ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn(_L("Event"), ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn(_L("What happened"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();

        for (int i = _log.Entries.Count - 1; i >= 0; i--)
        {
            RunLog.Entry entry = _log.Entries[i];
            if (_problemsOnly && !RunLog.IsProblem(entry.Event))
                continue;

            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextColored(QstTheme.TextMuted, entry.At.ToString("g", CultureInfo.CurrentCulture));
            ImGui.TableNextColumn();
            ImGui.TextColored(RunLog.IsProblem(entry.Event) ? QstTheme.Amber : QstTheme.Text, NameOf(entry.Event));
            ImGui.TableNextColumn();
            ImGui.TextWrapped(entry.Text);
            if (entry.Place is { } place)
                Genesis.Widgets.TextWrapped(place, QstTheme.TextMuted);
        }
    }

    private static void DrawSummary(RunSummary.Result run)
    {
        using var card = QstWidgets.Card();
        CultureInfo culture = CultureInfo.CurrentCulture;
        Genesis.Widgets.TextWrapped(_LF("Last run: {0} to {1}", run.From.ToString("g", culture), run.To.ToString(run.From.Date == run.To.Date ? "t" : "g", culture)), QstTheme.Accent);

        RunSummary.Totals totals = run.Totals;
        using ImRaii.TableDisposable table = ImRaii.Table("RunSummary", 2, ImGuiTableFlags.SizingFixedFit);
        if (!table)
            return;

        Row(_L("Time"), Time(run.To - run.From));
        if (run.Spent is { } spent && TimeUse.Shares(spent) is { Count: > 0 } shares)
            Row(_L("Spent on"), string.Join(", ", shares.Select(x => _LF("{0} {1}%", NameOf(x.Use), x.Percent))));
        Row(_L("Levels"), totals.Levels.Count == 0 ? "-" : string.Join(", ", totals.Levels.Select(x => _LF("{0} {1} to {2}", x.Job, x.From, x.To))));
        Row(_L("Quests"), totals.Quests.ToString("N0", culture));
        Row(_L("Duties"), totals.Duties.ToString("N0", culture));
        Row(_L("FATEs"), totals.Fates.ToString("N0", culture));
        Row(_L("Gil"), totals.Gil.ToString("+#,0;-#,0;0", culture));
        Row(_L("Deaths"), totals.Deaths.ToString("N0", culture), totals.Deaths > 0);
        Row(_L("Problems"), run.Problems == 0 ? "0" : _LF("{0}, {1} lost waiting to carry on", run.Problems, Time(run.Lost)), run.Problems > 0);

        static string Time(TimeSpan time) => _LF("{0} h {1} min", (int)time.TotalHours, time.Minutes);

        static void Row(string label, string value, bool isProblem = false)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextColored(QstTheme.TextMuted, label);
            ImGui.TableNextColumn();
            ImGui.TextColored(isProblem ? QstTheme.Amber : QstTheme.Text, value);
        }
    }

    private static string NameOf(ETimeUse use) => use switch
    {
        ETimeUse.Travel => _L("travel"),
        ETimeUse.Loading => _L("loading"),
        ETimeUse.Fights => _L("fights"),
        ETimeUse.Duties => _L("duties"),
        ETimeUse.Work => _L("talking and crafting"),
        ETimeUse.Waiting => _L("waiting"),
        _ => _L("retries"),
    };

    private static string NameOf(ERunEvent kind) => kind switch
    {
        ERunEvent.Started => _L("Started"),
        ERunEvent.Problem => _L("Problem"),
        ERunEvent.Retry => _L("Retry"),
        ERunEvent.Rerouted => _L("Other route"),
        ERunEvent.Skipped => _L("Skipped"),
        ERunEvent.Waiting => _L("Waiting"),
        ERunEvent.Resumed => _L("Carried on"),
        ERunEvent.Done => _L("Done"),
        _ => _L("Stopped"),
    };
}
