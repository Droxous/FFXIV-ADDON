namespace Questionable.Windows.ConfigComponents;

[RegisterSingleton]
internal sealed class RecoveryConfigComponent(
    IDalamudPluginInterface pluginInterface,
    Configuration configuration,
    TravelMemory travelMemory,
    WallMemory wallMemory,
    ShownBook shownBook,
    RunLogWindow runLogWindow) : ConfigComponent(pluginInterface, configuration)
{
    public void Draw()
    {
        bool enabled;
        using (QstWidgets.Section(_L("Keep running")))
        {
            enabled = DrawSwitch(_L("Carry on after a problem"),
                () => Configuration.Recovery.Enabled,
                value => Configuration.Recovery.Enabled = value,
                _L("Tries another way to get there, does the step again, and starts the run again if it still stops. Your own stops, stop conditions and a finished run always end it."));

            using var disabled = ImRaii.Disabled(!enabled);
            DrawNumber(_L("Give up after hours without progress"),
                () => Configuration.Recovery.GiveUpHours,
                value => Configuration.Recovery.GiveUpHours = value, 1, 24,
                help: _L("Counted from the last quest step the game moved on from. What you set under Stopping runs once it gives up."));
        }

        using (ImRaii.Disabled(!enabled))
        using (QstWidgets.Section(_L("Quests that keep failing")))
        {
            bool skip = DrawCheck(_L("Skip them for now and do other quests"),
                () => Configuration.Recovery.SkipFailingQuests,
                value => Configuration.Recovery.SkipFailingQuests = value,
                _L("A quest that stops the run twice at the same point is put aside. It gets another try when nothing else is left."));
            using var indent = ImRaii.PushIndent();
            using var disabled = ImRaii.Disabled(!skip);
            bool manual = DrawCheck(_L("Also skip steps that wait for you"),
                () => Configuration.Recovery.SkipManualSteps,
                value => Configuration.Recovery.SkipManualSteps = value,
                _L("Some steps can only be done by hand. When nobody does one, the quest is skipped for now."));
            using (ImRaii.Disabled(!manual))
                DrawNumber(_L("Minutes to wait for you"),
                    () => Configuration.Recovery.ManualStepMinutes,
                    value => Configuration.Recovery.ManualStepMinutes = value, 1, 120);
        }

        using (ImRaii.Disabled(!enabled))
        using (QstWidgets.Section(_L("Staying logged in")))
        {
            DrawCheck(_L("Don't get logged out for being idle"),
                () => Configuration.Recovery.KeepAwake,
                value => Configuration.Recovery.KeepAwake = value,
                _L("The game logs out characters that do nothing for a while, for example while a plan waits for a FATE or the next reset. Only while a run or plan is going."));
            DrawCheck(_L("Log in again and carry on"),
                () => Configuration.Recovery.LogBackIn,
                value => Configuration.Recovery.LogBackIn = value,
                _L("Needs Lifestream. Tries every few minutes for as long as set above. Stop the run before you log out yourself, or it brings you back."));
        }

        using (ImRaii.Disabled(!enabled))
        using (QstWidgets.Section(_L("Other plugins")))
            DrawCheck(_L("Go on when a plugin is idle but never reported back"),
                () => Configuration.Recovery.ConfirmIdlePlugins,
                value => Configuration.Recovery.ConfirmIdlePlugins = value,
                _L("After 90 seconds in which your character does nothing, a plugin that lost track of its work no longer blocks the run. Off: you confirm it by hand."));

        using (QstWidgets.Section(_L("Speed")))
            DrawCheck(_L("Shorten pauses when the game answers fast"),
                () => Configuration.Recovery.ShortPauses,
                value => Configuration.Recovery.ShortPauses = value,
                _L("Measures how long the game takes to react to you, and waits no longer than that after talking to someone. After a fight or a problem it takes the full pauses for a while."));

        using (QstWidgets.Section(_L("When stopped")))
            DrawCheck(_L("Defend you while you're away"),
                () => Configuration.Recovery.GuardWhileAway,
                value => Configuration.Recovery.GuardWhileAway = value,
                _L("When something attacks you while nothing is running and nobody has touched the controls for 20 seconds, it fights back and then stops again. Not in duties, and not on crafters or gatherers."));

        using (QstWidgets.Section(_L("What it learned")))
        {
            ImGui.TextUnformatted(_LF("{0} places are reached another way than usual.", travelMemory.Count));
            ImGui.TextUnformatted(_LF("Routes go around {0} invisible walls it ran into.", wallMemory.Count));
            ImGui.TextUnformatted(_LF("{0} ways and quest steps it learned from you.", shownBook.Count));
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.ClipboardList, _L("Open the run log")))
                runLogWindow.IsOpenAndUncollapsed = true;
            ImGui.SameLine();
            using (ImRaii.Disabled(travelMemory.Count + wallMemory.Count + shownBook.Count == 0))
                if (ImGuiComponentsLocal.CtrlIconButtonWithText(FontAwesomeIcon.Undo, _L("Forget these places"), _L("Hold CTRL to enable this button.")))
                {
                    travelMemory.Clear();
                    wallMemory.Clear();
                    shownBook.Clear();
                }
        }
    }
}
