// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using AtkValueType = FFXIVClientStructs.FFXIV.Component.GUI.AtkValueType;

namespace Questionable.Controller.Planning;

// What a round saw on the screen, to tell afterwards why it got nowhere.
internal sealed class ScreenNotes
{
    private const int MaxWindows = 12;
    private const string TalkName = "Talk";
    private static readonly TimeSpan LookEvery = TimeSpan.FromSeconds(0.4);
    private static readonly HashSet<string> Usual = new(StringComparer.Ordinal) { "ChatLog", "NamePlate", "SelectYesNoCountDown", TalkName };

    private readonly List<string> _windows = [];
    private DateTime _nextLook;
    private string? _said;

    public void Clear()
    {
        _windows.Clear();
        _said = null;
    }

    public unsafe void Look(DateTime now)
    {
        if (now < _nextLook)
            return;

        _nextLook = now + LookEvery;
        AtkStage* stage = AtkStage.Instance();
        if (stage == null || stage->RaptureAtkUnitManager == null)
            return;

        foreach (var unit in stage->RaptureAtkUnitManager->FocusedUnitsList.Entries)
        {
            AtkUnitBase* window = unit.Value;
            if (window == null || !window->IsVisible)
                continue;

            string name = window->NameString;
            if (name == TalkName && window->AtkValuesCount > 0 &&
                window->AtkValues[0] is { Type: AtkValueType.String or AtkValueType.ManagedString or AtkValueType.ConstString } text && text.String.HasValue)
                _said = new Lumina.Text.ReadOnly.ReadOnlySeStringSpan(text.String.Value).ExtractText();
            Note(name);
        }
    }

    // Each change once, so the order they came in can be read.
    internal void Note(string window)
    {
        if (window.Length == 0 || window[0] == '_' || Usual.Contains(window) || _windows.Count > 0 && _windows[^1] == window)
            return;

        _windows.Add(window);
        if (_windows.Count > MaxWindows)
            _windows.RemoveAt(0);
    }

    public override string ToString() =>
        $"windows: {(_windows.Count == 0 ? "none" : string.Join(" > ", _windows))}; last said: {(_said == null ? "nothing" : $"'{_said}'")}";
}
