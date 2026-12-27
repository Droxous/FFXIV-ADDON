// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Windows;

[RegisterSingleton]
internal sealed class RunLogWindow : LWindow
{
    private readonly RunLog _log;
    private readonly RunSummary _summary;
    private bool _problemsOnly;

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
        if (_summary.Text is { } summary)
            Genesis.Widgets.TextWrapped(_LF("This session: {0}", summary), QstTheme.Accent);

        Genesis.Widgets.Check(_L("Problems only"), ref _problemsOnly);
        ImGui.SameLine();
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Copy, _L("Copy")))
            ImGui.SetClipboardText(string.Join(Environment.NewLine, _log.Entries.Select(x => $"{x.At:yyyy-MM-dd HH:mm:ss} {x.Event}: {x.Text}{(x.Place is { } place ? $" ({place})" : "")}")));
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
