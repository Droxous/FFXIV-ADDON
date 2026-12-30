using PlanGoal = Questionable.Configuration.PlanGoal;

namespace Questionable.Windows;

// Tries what Tireless can do, one thing at a time, and shows what worked here.
[RegisterSingleton]
internal sealed class TestWindow : LWindow
{
    private readonly Planner _planner;
    private readonly TestBook _tests;
    private readonly Configuration _configuration;

    internal Func<string>? Report { get; set; }

    public TestWindow(Planner planner, TestBook tests, Configuration configuration)
        : base(_L("Test Page") + "###QuestionableTests")
    {
        _planner = planner;
        _tests = tests;
        _configuration = configuration;
        Size = new Vector2(620, 520);
        SizeCondition = ImGuiCond.FirstUseEver;
    }

    public override void DrawContent()
    {
        DrawTop();
        DrawTable();
    }

    private void DrawTop()
    {
        List<EGoal> open = [.. TestBook.Kinds.Where(x => _tests.Of(x)?.Outcome != ETestResult.Worked)];
        if (_planner.IsTesting)
        {
            if (Genesis.Widgets.DangerButton(_L("Stop")))
                _planner.Cancel();
            ImGui.SameLine();
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.StepForward, _L("Next test")))
                _planner.SkipCurrent();
        }
        else
        {
            using (ImRaii.Disabled(!_planner.CanTest || open.Count == 0))
                if (Genesis.Widgets.PrimaryButton(_LF("Test the {0} that haven't worked yet", open.Count)))
                    Try(open);
            if (ImGui.IsItemHovered(ImGuiHoveredFlags.AllowWhenDisabled))
                QstWidgets.Tooltip(_planner.CanTest
                    ? _L("Tries them one after the other, each of them once. That can take hours, and uses some gil, items and the day's allowances, as in a plan.")
                    : _L("Log in and stop the current run first."));
        }

        ImGui.SameLine();
        if (Report != null && ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.LifeRing, _L("Copy problem report")))
            ImGui.SetClipboardText(Report());
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(_L("Has these results in it, with the run log and the last errors. Character names are removed."));

        if (_planner is { IsTesting: true, Status: { } status })
            Genesis.Widgets.TextWrapped(status, QstTheme.Accent);
        else
            Genesis.Widgets.TextWrapped(_L("Tries what a plan can do, once each. It uses your own goal where the plan has one of that kind, and something small otherwise."), QstTheme.TextMuted);
    }

    private void DrawTable()
    {
        using ImRaii.TableDisposable table = ImRaii.Table("Tests", 4,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp | ImGuiTableFlags.ScrollY);
        if (!table)
            return;

        ImGui.TableSetupScrollFreeze(0, 1);
        ImGui.TableSetupColumn(_L("What"), ImGuiTableColumnFlags.WidthStretch, 2);
        ImGui.TableSetupColumn(_L("Result"), ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableSetupColumn(_L("Details"), ImGuiTableColumnFlags.WidthStretch, 3);
        ImGui.TableSetupColumn("##Try", ImGuiTableColumnFlags.WidthFixed);
        ImGui.TableHeadersRow();
        foreach (EGoal kind in TestBook.Kinds)
        {
            using ImRaii.IdDisposable id = ImRaii.PushId((int)kind);
            bool running = _planner.IsTesting && _planner.Current?.Goal.Kind == kind;
            DrawRow(GoalNames.Of(kind), GoalNames.Explain(kind), running, _tests.Of(kind));
            ImGui.TableNextColumn();
            using (ImRaii.Disabled(!_planner.CanTest))
                if (ImGui.SmallButton(_L("Try it")))
                    Try([kind]);
        }

        // These only come up when they are needed.
        foreach ((string label, TestBook.Result result) in _tests.Extras.OrderBy(x => x.Key, StringComparer.CurrentCulture))
            DrawRow(label, _L("Happens by itself between goals when it's needed."), running: false, result);
    }

    private static void DrawRow(string name, string help, bool running, TestBook.Result? result)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TextWrapped(name);
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(help);
        ImGui.TableNextColumn();
        (string text, Vector4 color) = running ? (_L("Running"), QstTheme.Accent) : result?.Outcome switch
        {
            ETestResult.Worked => (_L("Worked"), QstTheme.Success),
            ETestResult.Failed => (_L("Failed"), QstTheme.Amber),
            ETestResult.NotNow => (_L("Can't run now"), QstTheme.TextMuted),
            _ => (_L("Not tried yet"), QstTheme.TextMuted),
        };
        ImGui.TextColored(color, text);
        ImGui.TableNextColumn();
        if (result == null || running)
            return;

        string at = result.At.ToString("g", CultureInfo.CurrentCulture);
        ImGui.TextWrapped(result.Note ?? string.Empty);
        Genesis.Widgets.TextWrapped(result.FromPlan ? _LF("In a plan, {0}", at) : $"{at}, v{result.Version}", QstTheme.TextMuted);
    }

    private void Try(IEnumerable<EGoal> kinds)
    {
        List<PlanGoal> goals = [.. kinds.Select(x => TestBook.GoalFor(x, _configuration.Plan.Goals, y => Inventory.Count(y)))];
        _planner.StartTest(goals);
    }
}
