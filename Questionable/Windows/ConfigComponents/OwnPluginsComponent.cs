namespace Questionable.Windows.ConfigComponents;

// Versions and state of the plugins that belong to Tireless, in one place.
[RegisterSingleton]
internal sealed class OwnPluginsComponent(OwnPluginCheck check, IDalamudPluginInterface pluginInterface)
{
    internal Func<string>? Report { get; set; }

    public void Draw()
    {
        using IDisposable section = QstWidgets.Section(_L("The Tireless plugins"));
        IReadOnlyList<OwnPluginCheck.State> states = check.Find();
        DrawTable(states);
        if (!check.KnowsNewest)
            Genesis.Widgets.TextWrapped(_L("The newest versions aren't known yet."), QstTheme.TextMuted);

        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Redo, _L("Look for updates")))
            check.LookAgain();
        ImGui.SameLine();
        if (Report != null && ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.LifeRing, _L("Copy problem report")))
            ImGui.SetClipboardText(Report());
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(_L("One report for all of these plugins: their versions, what gets in their way and their last errors, with the run log and your plan. Character names are left out."));
    }

    private void DrawTable(IReadOnlyList<OwnPluginCheck.State> states)
    {
        using ImRaii.TableDisposable table = ImRaii.Table("OwnPlugins", 3,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp, new Vector2(Genesis.Widgets.Available, 0));
        if (!table)
            return;

        ImGui.TableSetupColumn("##Plugin", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##State", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##Actions", ImGuiTableColumnFlags.WidthFixed);
        foreach (OwnPluginCheck.State state in states)
            DrawRow(state);
    }

    private void DrawRow(OwnPluginCheck.State state)
    {
        using ImRaii.IdDisposable id = ImRaii.PushId(state.Plugin.InternalName);
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(state.Installed == null ? state.Plugin.Name : $"{state.Plugin.Name} v{state.Installed}");

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        (string text, Vector4 color) = state.Kind switch
        {
            OwnPluginCheck.EState.Good => (check.KnowsNewest ? _L("Up to date") : _L("On"), QstTheme.Success),
            OwnPluginCheck.EState.Outdated => (_LF("{0} is out", state.Plugin.Newest), QstTheme.Amber),
            OwnPluginCheck.EState.Off => (_L("Installed but off"), QstTheme.Amber),
            _ => (_L("Not installed"), QstTheme.TextMuted),
        };
        ImGui.TextColored(color, text);

        ImGui.TableNextColumn();
        if (state.Kind != OwnPluginCheck.EState.Good &&
            ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Plug, _L("Open installer")))
            pluginInterface.OpenPluginInstallerTo(state.Kind switch
            {
                OwnPluginCheck.EState.Missing => PluginInstallerOpenKind.AllPlugins,
                OwnPluginCheck.EState.Outdated => PluginInstallerOpenKind.UpdateablePlugins,
                _ => PluginInstallerOpenKind.InstalledPlugins,
            }, state.Plugin.Name);
    }
}
