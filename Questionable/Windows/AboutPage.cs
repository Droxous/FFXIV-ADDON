// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Windows;

internal static class AboutPage
{
    private const string OriginalRepository = "https://github.com/PunishXIV/Questionable";

    public static void Draw()
    {
        using (QstWidgets.Section(Brand.Name))
        {
            ImGui.TextWrapped(_L("Does quests, dungeons and daily activities for you, one after another, and keeps going when something fails."));
            ImGui.TextColored(QstTheme.TextMuted, $"v{typeof(AboutPage).Assembly.GetName().Version!.ToString(4)}, AGPL-3.0");
            DrawLink(_L("Source code"), Brand.Repository);
            ImGui.SameLine();
            DrawLink(_L("Report a problem"), Brand.Repository + "/issues");
        }

        // Not translated texts: they name the original on purpose.
        using (QstWidgets.Section(_L("Credits")))
        {
            ImGui.TextWrapped("Tireless is a fork of Questionable by alydev, Kagekazu, Liza Carvelli and its contributors. The quest paths and most of the questing come from them.");
            ImGui.TextWrapped("Please don't ask them for help with Tireless.");
            DrawLink("Questionable", OriginalRepository);
        }

        using (QstWidgets.Section(_L("Good to know")))
            ImGui.TextWrapped(_L("Automating the game is against the FINAL FANTASY XIV user agreement and can get your account suspended. Use it at your own risk."));
    }

    private static void DrawLink(string label, string url)
    {
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.ExternalLinkAlt, label))
            Process.Start(new ProcessStartInfo { FileName = url, UseShellExecute = true });
        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(url);
    }
}
