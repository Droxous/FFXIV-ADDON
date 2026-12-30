namespace Questionable.Windows;

[RegisterSingleton]
internal sealed class RunLogWindow : LWindow
{
    private readonly RunLog _log;
    private readonly RunSummary _summary;
    private readonly TrackRecord _trackRecord;
    private readonly FightMemory _fightMemory;
    private readonly QuestRegistry _questRegistry;
    private readonly TestWindow _testWindow;
    private bool _problemsOnly;
    private bool _showsRecord;

    internal Func<string>? Report { get; set; }

    public RunLogWindow(RunLog log, RunSummary summary, TrackRecord trackRecord, FightMemory fightMemory, QuestRegistry questRegistry, TestWindow testWindow)
        : base(_L("Run Log") + "###QuestionableRunLog")
    {
        _log = log;
        _summary = summary;
        _trackRecord = trackRecord;
        _fightMemory = fightMemory;
        _questRegistry = questRegistry;
        _testWindow = testWindow;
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
            QstWidgets.Tooltip(_L("Copies this log, where the run got stuck, what worked and what didn't, your plan, changed settings and plugin versions, to paste where you ask for help. Character names are left out."));
        ImGui.SameLine();
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Vial, _L("Test page")))
            _testWindow.IsOpenAndUncollapsed = true;
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(_L("Tries what a plan can do, one thing at a time, and shows what worked."));
        ImGui.SameLine();
        Genesis.Widgets.Check(_L("Problems only"), ref _problemsOnly);
        ImGui.SameLine();
        Genesis.Widgets.Check(_L("What worked"), ref _showsRecord);
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(_L("Shows which goals, new quest routes and story fights worked for you so far, and what was wrong with the others."));
        if (_showsRecord)
        {
            DrawRecord();
            return;
        }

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

    private void DrawRecord()
    {
        ImGui.SameLine();
        if (ImGuiComponentsLocal.CtrlIconButtonWithText(FontAwesomeIcon.Trash, _L("Forget all"), _L("Hold CTRL to enable this button. New routes that failed are tried again then.")))
        {
            _trackRecord.Clear();
            _fightMemory.Clear();
        }

        List<(string Name, string Kind, int Worked, int Failed, string? Problem)> rows =
        [
            .. _trackRecord.Goals.Values.Select(x => (x.Name, _L("Goal"), x.Worked, x.Failed, x.Problem)),
            .. _trackRecord.Quests.Values.Where(x => x.IsNew || x.Failed > 0).OrderByDescending(x => x.At)
                .Select(x => (x.Name, x.IsNew ? _L("New route") : _L("Quest"), x.Worked, x.Failed, x.Problem)),
            .. _fightMemory.Fights.Where(x => x.Value.IsCareful).OrderByDescending(x => x.Value.At)
                .Select(x => (FightName(x.Key), _L("Fight"), x.Value.Won, x.Value.Lost, x.Value.Change)),
        ];
        if (_problemsOnly)
            rows.RemoveAll(x => x.Failed == 0 || x.Problem == null);
        if (rows.Count == 0)
        {
            ImGui.TextDisabled(_L("Nothing yet. Goals, new quest routes and lost story fights show up here."));
            return;
        }

        using ImRaii.TableDisposable table = ImRaii.Table("TrackRecord", 4,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(_L("What"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn(_L("Worked"), ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn(_L("Failed"), ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn(_L("Details"), ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableHeadersRow();
        foreach ((string name, string kind, int worked, int failed, string? problem) in rows)
        {
            ImGui.TableNextRow();
            ImGui.TableNextColumn();
            ImGui.TextWrapped(name);
            Genesis.Widgets.TextWrapped(kind, QstTheme.TextMuted);
            ImGui.TableNextColumn();
            ImGui.TextColored(QstTheme.Text, worked.ToString("N0", CultureInfo.CurrentCulture));
            ImGui.TableNextColumn();
            ImGui.TextColored(failed > 0 ? QstTheme.Amber : QstTheme.Text, failed.ToString("N0", CultureInfo.CurrentCulture));
            ImGui.TableNextColumn();
            ImGui.TextWrapped(problem ?? "");
        }
    }

    // Keys are the quest and its sequence.
    private string FightName(string key) =>
        ElementId.TryFromString(key.Split('/')[0], out ElementId? id) && id != null && _questRegistry.TryGetQuest(id, out Quest? quest) ? quest.Info.Name : key;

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
