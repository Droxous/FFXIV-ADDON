using Dalamud.Interface.Utility;
using System.Collections.Concurrent;
using System.Collections.ObjectModel;
using System.Reflection;
using ECommons.ExcelServices;
using Dalamud.Utility;
namespace Questionable.Windows.ConfigComponents;

[RegisterSingleton]
internal sealed class PluginConfigComponent
(
    IDalamudPluginInterface pluginInterface,
    Configuration configuration,
    CombatController combatController,
    ICommandManager commandManager,
    IChatGui chatGui,
    PluginAdvice advice,
    OwnPluginsComponent ownPlugins,
    MappingTheRealmIpc mappingTheRealm,
    ILogger<PluginConfigComponent> logger) : ConfigComponent(pluginInterface, configuration)
{
    private const string NightmareXivRepositoryUrl =
        "https://github.com/NightmareXIV/MyDalamudPlugins/raw/main/pluginmaster.json";

    private static readonly string[] NightmareXivMirrors =
    [
        "https://raw.githubusercontent.com/NightmareXIV/MyDalamudPlugins/main/pluginmaster.json"
    ];

    private const string PunishRepositoryUrl = "https://love.puni.sh/ment.json";
    private static readonly string[] PunishMirrors =
    [
        "https://puni.sh/api/plugins"
    ];
    private const string DalamudOfficialRepo = "https://kamori.goats.dev/Plugin/PluginMaster";

    private readonly IDalamudPluginInterface _pluginInterface = pluginInterface;
    private readonly Configuration _configuration = configuration;
    private readonly CombatController _combatController = combatController;
    private readonly ICommandManager _commandManager = commandManager;
    private readonly IChatGui _chatGui = chatGui;
    private readonly ILogger<PluginConfigComponent> _logger = logger;
    private readonly ConcurrentDictionary<string, byte> _installingPlugins = new();

    private static readonly ReadOnlyDictionary<ECombatModule, PluginInfo> CombatPlugins =
        new Dictionary<ECombatModule, PluginInfo>
        {
            {
                ECombatModule.BossMod,
                new("Boss Mod",
                    "BossMod",
                    _L("Combat and boss mechanics"),
                    new("https://github.com/awgil/ffxiv_bossmod"),
                    new("https://puni.sh/api/repository/veyn"),
                    "/vbm")
            },
            {
                ECombatModule.WrathCombo,
                new("Wrath Combo",
                    WrathComboModule.PluginName,
                    _L("Combat rotations, instead of Boss Mod's"),
                    new("https://github.com/PunishXIV/WrathCombo"),
                    new(PunishRepositoryUrl),
                    "/wrath",
                    MirrorUrls: PunishMirrors)
            }
        }.AsReadOnly();

    // Stands in for Boss Mod.
    private static readonly PluginInfo TirelessBoss =
        new(Brand.Boss,
            Brand.BossPlugin,
            _L("Combat and boss mechanics, instead of the original Boss Mod"),
            new("https://github.com/Droxous/TirelessBoss"),
            new(Brand.PluginList),
            Brand.BossCommand,
            MirrorUrls: ["https://github.com/Droxous/TirelessBoss/releases/latest/download/repo.json"]);

    // Stands in for Wrath Combo.
    private static readonly PluginInfo TirelessCombat =
        new(Brand.Combat,
            Brand.CombatPlugin,
            _L("Combat rotations, instead of the original Wrath Combo. Uninstall that to use it."),
            new("https://github.com/Droxous/TirelessCombat"),
            new(Brand.PluginList),
            Brand.CombatCommand,
            MirrorUrls: ["https://github.com/Droxous/TirelessCombat/releases/latest/download/repo.json"]);

    // Stands in for AutoDuty.
    private static readonly PluginInfo TirelessDuty =
        new(Brand.Duty,
            Brand.DutyPlugin,
            _L("Dungeons and trials, instead of the original AutoDuty. Turn AutoDuty off to use it."),
            new("https://github.com/Droxous/TirelessDuty"),
            new(Brand.PluginList),
            Brand.DutyCommand,
            MirrorUrls: ["https://github.com/Droxous/TirelessDuty/releases/latest/download/repo.json"]);

    // Stands in for Knightshopper.
    private static readonly PluginInfo TirelessShopper =
        new(Brand.Shop,
            Brand.ShopPlugin,
            _L("Buying: quest items, craft materials and the plan's shopping, instead of the original Knightshopper. Turn that off to use it."),
            new("https://github.com/Droxous/TirelessShopper"),
            new(Brand.PluginList),
            Brand.ShopCommand,
            MirrorUrls: ["https://github.com/Droxous/TirelessShopper/releases/latest/download/repo.json"]);

    private static readonly IReadOnlyList<PluginInfo> RequiredPlugins =
    [
        new(Brand.Navigation,
            Brand.NavigationPlugin,
            _L("Moving to quest objectives, in any zone"),
            new("https://github.com/Droxous/FFXIV-NAV"),
            new(Brand.PluginList),
            Brand.NavigationCommand,
            MirrorUrls: ["https://github.com/Droxous/FFXIV-NAV/releases/latest/download/repo.json"]),
        new("TextAdvance",
            "TextAdvance",
            _L("Accepting and turning in quests, skipping dialogue"),
            new("https://github.com/NightmareXIV/TextAdvance"),
            new(NightmareXivRepositoryUrl),
            "/at c",
            MirrorUrls: NightmareXivMirrors),
    ];

    // What the goals of a plan use.
    private static readonly IReadOnlyList<PluginInfo> GoalPluginInfos =
    [
        new("Artisan",
            "Artisan",
            _L("Crafting: quests, leveling, levequests, Grand Company supplies and collectables"),
            new("https://github.com/PunishXIV/Artisan"),
            new(PunishRepositoryUrl),
            "/artisan",
            MirrorUrls: PunishMirrors),
        new("Gather & Chill",
            "GatherChill",
            _L("Gathering: quests, the journal, leveling, craft materials, treasure maps and collectables"),
            new("https://github.com/LeontopodiumNivale14/Gather-Chill"),
            new("https://puni.sh/api/repository/ice"),
            "/gatherchill"),
        new("vnavmesh",
            "vnavmesh",
            _L("Walking for Gather & Chill, which looks for this plugin. It can stay off; Questionable turns it on while gathering"),
            new("https://github.com/awgil/ffxiv_navmesh"),
            new("https://puni.sh/api/repository/veyn")),
        new("Knightshopper",
            KnightshopperIpc.PluginName,
            _L("Buying: quest items, craft materials and the plan's shopping (allow Questionable in its settings)"),
            new("https://github.com/Knightmore/Knightshopper"),
            new("https://puni.sh/api/repository/knightmore")),
        new("AutoDuty",
            "AutoDuty",
            _L("Dungeons and trials: quests, leveling, tomestones, Wondrous Tails and hunting logs"),
            new("https://github.com/erdelf/AutoDuty"),
            new("https://puni.sh/api/repository/erdelf"),
            "/ad"),
        new("WahTools",
            "WahTools",
            _L("Fishing (Feesh): quests, leveling, levequests, Grand Company supplies and collectables"),
            new("https://git.wahapp.com/wah/WahTools"),
            new("https://puni.sh/api/repository/wah"),
            "/feesh"),
        new("AutoRetainer",
            "AutoRetainer",
            _L("Handing in gear for company seals, and several characters in a row"),
            new("https://github.com/PunishXIV/AutoRetainer"),
            new(PunishRepositoryUrl),
            "/ays",
            MirrorUrls: PunishMirrors),
        new("Lifestream",
            "Lifestream",
            _L("Going home after a run, logging in again, and switching characters"),
            new("https://github.com/NightmareXIV/Lifestream"),
            new(NightmareXivRepositoryUrl),
            "/lifestream",
            MirrorUrls: NightmareXivMirrors),
        new("Satisfy",
            "vsatisfy",
            _L("Custom deliveries"),
            new("https://github.com/awgil/ffxiv_satisfy"),
            new("https://puni.sh/api/repository/veyn"),
            "/vsatisfy"),
    ];

    private static readonly IReadOnlyList<PluginInfo> ExtraPlugins =
    [
        new("JunkAway",
            JunkAwayAccess.PluginName,
            _L("Selling junk by your own rules when the bags fill up during a plan"),
            new("https://github.com/Droxous/JunkAway"),
            new(Brand.PluginList),
            "/junkaway",
            MirrorUrls: ["https://github.com/Droxous/JunkAway/releases/latest/download/repo.json"]),
        new("MogVault",
            "MogVault",
            _L("Knowing which craft materials your retainers hold (with AutoRetainer)"),
            new("https://github.com/Knightmore/MogVault"),
            new("https://puni.sh/api/repository/knightmore")),
        new("Mogmail",
            "Mogmail",
            _L("Claiming Mog Station and reward mail"),
            new("https://github.com/Nexaii/Mogmail"),
            new("https://puni.sh/api/repository/nexai"),
            "/mogmail"),
        new("NotificationMaster",
            "NotificationMaster",
            _L("Notifications outside the game"),
            new("https://github.com/NightmareXIV/NotificationMaster"),
            null,
            "/pnotify"),
        new("Stylist",
            "Stylist",
            _L("Equipping gear upgrades"),
            new("https://github.com/NightmareXIV/Stylist"),
            new(NightmareXivRepositoryUrl),
            "/stylist c",
            MirrorUrls: NightmareXivMirrors),
        new("QuestMap",
            "QuestMap",
            _L("'View in Quest Map' buttons (quest info and quest graph)"),
            new("https://github.com/GemPlugins/QuestMap"),
            null,
            "/quests"),
    ];

    public void DrawPage()
    {
        ownPlugins.Draw();
        using IDisposable section = QstWidgets.Section(_L("Plugins"));
        Draw(out bool allRequiredInstalled);

        ImGui.Spacing();
        if (allRequiredInstalled)
            ImGui.TextColored(QstTheme.Success, _L("All required plugins are installed."));
        else
            ImGui.TextColored(QstTheme.Danger, _L("Required plugins are missing, Questionable will not work properly."));
    }

    public void Draw(out bool allRequiredInstalled, bool combatPicker = false)
    {
        allRequiredInstalled = !HasMissingRequiredPlugins();
        if (combatPicker)
        {
            DrawCombatPicker();
            ImGui.Separator();
        }

        DrawTable(Genesis.Widgets.Available);
    }

    internal void DrawCombatPicker()
    {
        ECombatModule[] modules = [ECombatModule.None, ECombatModule.BossMod, ECombatModule.WrathCombo];
        string[] labels =
            [.. modules.Select(x => x == ECombatModule.None ? _L("None (fight yourself)") : CombatPlugin(x).DisplayName)];
        using (ImRaii.Disabled(_combatController.IsRunning))
        {
            int index = Math.Max(0, Array.IndexOf(modules, _configuration.General.CombatModule));
            Genesis.Widgets.ComboRow(_L("Combat plugin"), labels[index], () =>
            {
                for (int i = 0; i < modules.Length; i++)
                {
                    if (!ImGui.Selectable(labels[i], i == index))
                        continue;

                    _configuration.General.CombatModule = modules[i];
                    _pluginInterface.SavePluginConfig(_configuration);
                }
            }, _L("Questionable is built and tested with Boss Mod, which moves you and fights. With Wrath Combo, Boss Mod only moves you and Wrath Combo presses the buttons."));
        }

        if (!IsCombatPluginReady())
            ImGui.TextColored(QstTheme.Danger, _LF("{0} isn't installed or loaded; install it on the Plugins page.",
                CombatPlugin(_configuration.General.CombatModule).DisplayName));
    }

    private void DrawTable(float width)
    {
        using ImRaii.TableDisposable table = ImRaii.Table("Plugins", 3,
            ImGuiTableFlags.RowBg | ImGuiTableFlags.BordersInnerH | ImGuiTableFlags.SizingStretchProp,
            new Vector2(width, 0));
        if (!table)
            return;

        SetUpColumns();
        HashSet<string> needed = NeededByPlan();
        List<PluginInfo> required = RequiredWithCombat();
        DrawGroup(_L("Required"), required, needed, _L("Install all required plugins"));
        List<PluginInfo> forGoals = ForGoals();
        DrawGroup(_L("For the plan's activities"), forGoals, needed, _L("Install all of these"));
        DrawGroup(_L("Optional"), [.. CombatPlugins.Values.Append(TirelessBoss).Append(TirelessCombat).Append(TirelessDuty).Append(TirelessShopper).Except(required).Except(forGoals), .. ExtraPlugins], needed);
    }

    private List<PluginInfo> ForGoals()
    {
        bool duty = HasTirelessDuty(_pluginInterface.InstalledPlugins);
        // Installing Knightshopper would take the shopping away from Tireless Shopper.
        bool shopper = KnightshopperIpc.PrefersTirelessShopper(_pluginInterface.InstalledPlugins);
        return
        [
            .. GoalPluginInfos.Select(x => duty && x.InternalName == AutoDutyIpc.PluginName ? TirelessDuty
                : shopper && x.InternalName == KnightshopperIpc.PluginName ? TirelessShopper : x),
        ];
    }

    // Goals name the original.
    private static bool IsNeeded(IEnumerable<string> needed, PluginInfo plugin) =>
        needed.Contains(plugin == TirelessDuty ? AutoDutyIpc.PluginName
            : plugin == TirelessShopper ? KnightshopperIpc.PluginName
            : plugin.InternalName == "vnavmesh" ? "GatherChill" : plugin.InternalName);

    private HashSet<string> NeededByPlan() =>
        GoalPlugins.For(_configuration, Svc.PlayerState.IsLoaded ? JobLeveling.CurrentJob : Job.ADV);

    // Those the goal uses that aren't there, each with its button.
    internal void DrawMissing(Configuration.PlanGoal goal)
    {
        IReadOnlyList<string> needed = GoalPlugins.For(goal, JobLeveling.CurrentJob);
        List<PluginInfo> missing = [.. ForGoals().Where(x => IsNeeded(needed, x) && FindInstalledPlugin(x) == null)];
        if (missing.Count == 0)
            return;

        using ImRaii.TableDisposable table = ImRaii.Table("MissingPlugins", 3, ImGuiTableFlags.SizingStretchProp,
            new Vector2(Genesis.Widgets.Available, 0));
        if (!table)
            return;

        SetUpColumns();
        foreach (PluginInfo plugin in missing)
            DrawRow(plugin, isNeeded: true);
    }

    private static void SetUpColumns()
    {
        ImGui.TableSetupColumn("##Status", ImGuiTableColumnFlags.WidthFixed, ImGui.GetFrameHeight());
        ImGui.TableSetupColumn("##Plugin", ImGuiTableColumnFlags.WidthStretch);
        ImGui.TableSetupColumn("##Actions", ImGuiTableColumnFlags.WidthFixed);
    }

    private void DrawGroup(string label, IReadOnlyList<PluginInfo> plugins, HashSet<string> needed, string? installAll = null)
    {
        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextColored(QstTheme.Accent, label);
        ImGui.TableNextColumn();
        if (installAll != null && plugins.Any(x => FindInstalledPlugin(x) == null))
        {
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Download, $"{installAll}##{label}"))
                _ = InstallMissingAsync(plugins);
            if (ImGui.IsItemHovered())
                QstWidgets.Tooltip(_L("Adds the plugin repositories that are missing and installs these plugins."));
        }

        foreach (PluginInfo plugin in plugins)
            DrawRow(plugin, IsNeeded(needed, plugin));
    }

    private void DrawRow(PluginInfo plugin, bool isNeeded)
    {
        using ImRaii.IdDisposable id = ImRaii.PushId("plugin_" + plugin.DisplayName);
        IExposedPlugin? installedPlugin = FindInstalledPlugin(plugin, requireLoaded: false);
        bool isLoaded = IsThere(plugin);

        ImGui.TableNextRow();
        ImGui.TableNextColumn();
        DrawStatus(isLoaded);

        ImGui.TableNextColumn();
        ImGui.AlignTextToFramePadding();
        ImGui.TextUnformatted(installedPlugin != null
            ? $"{plugin.DisplayName} v{installedPlugin.Version}"
            : plugin.DisplayName);

        if (installedPlugin != null && !isLoaded)
            ImGui.TextColored(QstTheme.Amber, _L("Installed but not loaded"));
        else
            DrawNote(plugin.Details);
        if (isLoaded)
            foreach (PluginAdvice.Advice hint in advice.Find().Where(x => x.Plugin == plugin.InternalName))
                DrawNote(hint.Text, QstTheme.Amber);
        if (isNeeded && !isLoaded)
            ImGui.TextColored(QstTheme.Amber, _L("Your plan needs this"));

        ImGui.TableNextColumn();
        DrawActions(plugin, installedPlugin, isLoaded);
    }

    private static void DrawNote(string text, Vector4? color = null)
    {
        if (string.IsNullOrEmpty(text))
            return;

        // The card's own wrap position lies behind the buttons column.
        using (ImRaii.TextWrapPos(0))
            ImGui.TextColored(color ?? QstTheme.TextMuted, text);
    }

    private void DrawStatus(bool ok)
    {
        using (_pluginInterface.UiBuilder.IconFontFixedWidthHandle.Push())
        {
            ImGui.AlignTextToFramePadding();
            ImGui.TextColored(ok ? QstTheme.Success : QstTheme.Danger,
                (ok ? FontAwesomeIcon.Check : FontAwesomeIcon.Times).ToIconString());
        }
    }

    private void DrawActions(PluginInfo plugin, IExposedPlugin? installedPlugin, bool isLoaded)
    {
        if (isLoaded)
        {
            bool hasCommand = plugin.ConfigCommand is { } command && command.StartsWith('/');
            if (hasCommand || installedPlugin is { HasConfigUi: true } or { HasMainUi: true })
            {
                if (ImGuiComponentsLocal.IconButton(FontAwesomeIcon.Cog))
                {
                    if (hasCommand)
                        _commandManager.ProcessCommand(plugin.ConfigCommand!);
                    else if (installedPlugin!.HasConfigUi)
                        installedPlugin.OpenConfigUi();
                    else
                        installedPlugin!.OpenMainUi();
                }

                if (ImGui.IsItemHovered())
                    QstWidgets.Tooltip(_L("Open settings"));
            }
        }
        else if (installedPlugin != null)
        {
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Plug, _L("Open installer")))
                _pluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins, plugin.DisplayName);
        }
        else
            DrawInstallButtons(plugin);
    }

    public void InstallMissingPlugins()
        => _ = InstallMissingAsync(RequiredWithCombat());

    private async Task InstallMissingAsync(IReadOnlyList<PluginInfo> plugins)
    {
        foreach (PluginInfo plugin in plugins)
            await TryInstallIfMissingAsync(plugin).ConfigureAwait(false);
    }

    private async Task TryInstallIfMissingAsync(PluginInfo plugin)
    {
        IExposedPlugin? installed = FindInstalledPlugin(plugin, requireLoaded: false);
        if (installed is { IsLoaded: true })
            return;

        if (installed != null || IsPluginPresent(plugin.InternalName))
        {
            _pluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins, plugin.DisplayName);
            return;
        }

        await StartInstallAsync(plugin).ConfigureAwait(false);
    }

    private string _missingRequired = "";

    internal string MissingRequiredPlugins()
    {
        if (!EzThrottler.Throttle("MissingRequiredPlugins", 1000))
            return _missingRequired;

        _missingRequired = string.Join(", ", RequiredWithCombat()
            .Where(plugin => !IsThere(plugin))
            .Select(plugin => plugin.DisplayName));
        return _missingRequired;
    }

    private readonly HashSet<string> _seenLoaded = [];
    private string _lost = "";

    // Without one that was never on, the player chose to run without it.
    internal string LostPlugins() => _lost;

    // anew: nothing runs, so only what is on now counts.
    internal void NoteLoaded(bool anew)
    {
        if (anew)
            _seenLoaded.Clear();

        List<PluginInfo> required = RequiredWithCombat();
        _seenLoaded.UnionWith(required.Where(IsThere).Select(RoleOf));
        _lost = string.Join(", ", required.Where(x => _seenLoaded.Contains(RoleOf(x)) && !IsThere(x)).Select(x => x.DisplayName));
    }

    // Once the own plugin is gone, the original that is turned off is the one that's asked for.
    private static string RoleOf(PluginInfo plugin) =>
        plugin == TirelessBoss ? CombatPlugins[ECombatModule.BossMod].InternalName
        : plugin == TirelessCombat ? CombatPlugins[ECombatModule.WrathCombo].InternalName
        : plugin.InternalName;

    // Quest battles need Boss Mod with every combat plugin.
    private List<PluginInfo> RequiredWithCombat()
    {
        List<PluginInfo> required = [.. RequiredPlugins, CombatPlugin(ECombatModule.BossMod)];
        if (_configuration.General.CombatModule is not (ECombatModule.None or ECombatModule.BossMod) &&
            CombatPlugins.ContainsKey(_configuration.General.CombatModule))
            required.Add(CombatPlugin(_configuration.General.CombatModule));
        return required;
    }

    private PluginInfo CombatPlugin(ECombatModule module) =>
        module switch
        {
            ECombatModule.BossMod when HasTirelessBoss(_pluginInterface.InstalledPlugins) => TirelessBoss,
            // Installing Wrath Combo would take the fights away from Tireless Combat.
            ECombatModule.WrathCombo when !WrathComboModule.IsInstalled(_pluginInterface.InstalledPlugins) => TirelessCombat,
            _ => CombatPlugins[module],
        };

    // While neither is on, Boss Mod is the one to turn on if both are installed.
    internal static bool HasTirelessBoss(IEnumerable<IExposedPlugin> installed)
    {
        List<IExposedPlugin> plugins = [.. installed];
        return BossModIpc.FindLoaded(plugins) is { } loaded
            ? loaded == Brand.BossPlugin
            : FindInstalledPlugin(plugins, BossModIpc.PluginName, requireLoaded: false) == null &&
              FindInstalledPlugin(plugins, Brand.BossPlugin, requireLoaded: false) != null;
    }

    // While neither is on, AutoDuty is the one to turn on if both are installed.
    internal static bool HasTirelessDuty(IEnumerable<IExposedPlugin> installed)
    {
        List<IExposedPlugin> plugins = [.. installed];
        return AutoDutyIpc.FindLoaded(plugins) is { } loaded
            ? loaded == Brand.DutyPlugin
            : FindInstalledPlugin(plugins, AutoDutyIpc.PluginName, requireLoaded: false) == null &&
              FindInstalledPlugin(plugins, Brand.DutyPlugin, requireLoaded: false) != null;
    }

    private bool HasMissingRequiredPlugins()
        => RequiredWithCombat().Any(plugin => !IsThere(plugin));

    // While it fishes, the original stands in for Tireless Navigation.
    private bool IsThere(PluginInfo plugin) =>
        FindInstalledPlugin(plugin, requireLoaded: true) != null ||
        plugin.InternalName == Brand.NavigationPlugin && NavigationSwap.HasNavigation(_pluginInterface.InstalledPlugins, _configuration) &&
        mappingTheRealm.IsReady();

    private bool IsCombatPluginReady()
    {
        ECombatModule combatModule = _configuration.General.CombatModule;
        return combatModule == ECombatModule.None ||
               FindInstalledPlugin(CombatPlugin(combatModule), requireLoaded: true) != null;
    }

    private void DrawInstallButtons(PluginInfo plugin)
    {
        bool installing = _installingPlugins.ContainsKey(plugin.InternalName);
        using (ImRaii.Disabled(installing))
        {
            if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Download,
                    installing ? _L("Installing...") : _L("Install plugin")))
                _ = StartInstallAsync(plugin);
        }

        if (ImGui.IsItemHovered())
            QstWidgets.Tooltip(_LF("Install {0} from its plugin repository.", plugin.DisplayName));

        ImGui.SameLine();
        if (ImGuiComponentsLocal.IconButtonWithText(FontAwesomeIcon.Globe, _L("Open website")))
            Util.OpenLink(plugin.WebsiteUri.ToString());
    }

    private string? FindConfiguredRepository(PluginInfo plugin)
    {
        List<string> configured = GetRepositoryUrls();
        return plugin.RepositoryUrls.Select(url => FindMatchingRepository(configured, url)).FirstOrDefault(x => x != null);
    }

    internal static string? FindMatchingRepository(IEnumerable<string> configuredUrls, string repoUrl)
        => configuredUrls.FirstOrDefault(configured => IsSameRepository(configured, repoUrl));

    internal static bool IsSameRepository(string a, string b)
        => string.Equals(WithoutQuery(a), WithoutQuery(b), StringComparison.OrdinalIgnoreCase);

    private static string WithoutQuery(string url)
    {
        int query = url.IndexOf('?', StringComparison.Ordinal);
        return (query >= 0 ? url[..query] : url).Trim().TrimEnd('/');
    }

    private List<string> GetRepositoryUrls()
    {
        try
        {
            object config = DalamudReflector.GetService("Dalamud.Configuration.Internal.DalamudConfiguration");
            if (config.GetFoP("ThirdRepoList") is not System.Collections.IEnumerable repos)
                return [];

            return repos.Cast<object>().Select(repo => repo.GetFoP("Url") as string).OfType<string>().ToList();
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Could not read the configured plugin repositories");
            return [];
        }
    }

    private async Task StartInstallAsync(PluginInfo plugin)
    {

        if (IsPluginPresent(plugin.InternalName))
        {
            _chatGui.Print(_LF("{0} is already installed.", plugin.DisplayName), CommandHandler.MessageTag,
                CommandHandler.TagColor);
            if (FindInstalledPlugin(plugin, requireLoaded: true) == null)
                _pluginInterface.OpenPluginInstallerTo(PluginInstallerOpenKind.InstalledPlugins, plugin.DisplayName);
            return;
        }

        if (!_installingPlugins.TryAdd(plugin.InternalName, 0))
            return;

        string repoUrl = FindConfiguredRepository(plugin)
                         ?? plugin.DalamudRepositoryUri?.ToString()
                         ?? DalamudOfficialRepo;
        try
        {
            if (await InstallFromRepositoryAsync(repoUrl, plugin.InternalName).ConfigureAwait(false))
            {
                _chatGui.Print(_LF("Installed {0}.", plugin.DisplayName), CommandHandler.MessageTag,
                    CommandHandler.TagColor);
            }
            else if (IsPluginPresent(plugin.InternalName))
            {
                _chatGui.Print(_LF("{0} is already installed.", plugin.DisplayName), CommandHandler.MessageTag,
                    CommandHandler.TagColor);
            }
            else
            {
                _chatGui.PrintError(
                    _LF("Could not install {0}. Check the plugin installer for details.", plugin.DisplayName),
                    CommandHandler.MessageTag, CommandHandler.TagColor);
            }
        }
        catch (Exception e) when (IsInstallConflict(e))
        {
            if (IsPluginPresent(plugin.InternalName))
            {
                _chatGui.Print(_LF("{0} is already installed.", plugin.DisplayName), CommandHandler.MessageTag,
                    CommandHandler.TagColor);
                return;
            }

            if (TryRemoveLeftoverFiles(plugin.InternalName, out string? leftoverPath)
                && await InstallFromRepositoryAsync(repoUrl, plugin.InternalName).ConfigureAwait(false))
            {
                _chatGui.Print(_LF("Removed leftover {0} files and installed the plugin.", plugin.DisplayName),
                    CommandHandler.MessageTag, CommandHandler.TagColor);
                return;
            }

            _chatGui.PrintError(
                _LF("Could not install {0}: leftover files at '{1}' are in use. Close the game or delete that folder, then try again.",
                    plugin.DisplayName, leftoverPath ?? plugin.InternalName),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            _logger.LogWarning(e, "{Plugin} leftover files at {Path} blocked install", plugin.InternalName,
                leftoverPath);
        }
        catch (Exception e)
        {
            if (IsPluginPresent(plugin.InternalName))
            {
                _chatGui.Print(_LF("{0} is already installed.", plugin.DisplayName), CommandHandler.MessageTag,
                    CommandHandler.TagColor);
                return;
            }

            _chatGui.PrintError(
                _LF("Could not install {0}. Check the plugin installer for details.", plugin.DisplayName),
                CommandHandler.MessageTag, CommandHandler.TagColor);
            _logger.LogError(e, "Failed to install {Plugin}", plugin.InternalName);
        }
        finally
        {
            _installingPlugins.TryRemove(plugin.InternalName, out _);
        }
    }

    private static bool IsInstallConflict(Exception exception)
    {
        for (Exception? current = exception; current != null; current = current.InnerException)
        {
            if (current is IOException or UnauthorizedAccessException)
                return true;
        }

        return false;
    }

    // ECommons' AddPlugin fails on Dalamud's optional parameter; bind by name.
    private async Task<bool> InstallFromRepositoryAsync(string repoUrl, string internalName)
    {
        var plugins = await DalamudReflector.GetPluginMaster(repoUrl).ConfigureAwait(false);
        if (plugins == null || plugins.Count == 0)
        {
            _logger.LogError("No plugin manifests returned from {RepoUrl}", repoUrl);
            return false;
        }

        object? manifest = plugins.FirstOrDefault(candidate =>
            string.Equals((string?)candidate.GetFoP("InternalName"), internalName, StringComparison.Ordinal));
        if (manifest == null)
        {
            _logger.LogError("Plugin {InternalName} was not found in {RepoUrl}", internalName, repoUrl);
            return false;
        }

        if (!DalamudReflector.HasRepo(repoUrl) && !repoUrl.Equals(DalamudOfficialRepo, StringComparison.Ordinal))
            DalamudReflector.AddRepo(repoUrl, enabled: true);

        DalamudReflector.SaveDalamudConfig();
        DalamudReflector.ReloadPluginMasters();

        if (!IsPluginPresent(internalName))
            TryRemoveLeftoverFiles(internalName, out _);

        object pluginManager = DalamudReflector.GetPluginManager();
        MethodInfo? installMethod = pluginManager.GetType()
            .GetMethods(BindingFlags.Instance | BindingFlags.Public)
            .Where(method => method.Name == "InstallPluginAsync")
            .OrderBy(method => method.GetParameters().Length)
            .FirstOrDefault();
        if (installMethod == null)
        {
            _logger.LogError("PluginManager.InstallPluginAsync was not found");
            return false;
        }

        object?[] arguments = BindInstallArguments(installMethod, manifest);
        if (installMethod.Invoke(pluginManager, arguments) is not Task installTask)
        {
            _logger.LogError("InstallPluginAsync did not return a Task");
            return false;
        }

        await installTask.ConfigureAwait(false);

        object? localPlugin = installTask.GetFoP("Result");
        return localPlugin != null && (bool)localPlugin.GetFoP("IsLoaded")!;
    }

    private static object?[] BindInstallArguments(MethodInfo installMethod, object manifest)
    {
        ParameterInfo[] parameters = installMethod.GetParameters();
        var arguments = new object?[parameters.Length];
        for (int i = 0; i < parameters.Length; i++)
        {
            arguments[i] = parameters[i].Name switch
            {
                "repoManifest" => manifest,
                "useTesting" => false,
                "reason" => PluginLoadReason.Installer,
                _ => parameters[i].HasDefaultValue
                    ? parameters[i].DefaultValue
                    : parameters[i].ParameterType.IsValueType
                        ? Activator.CreateInstance(parameters[i].ParameterType)
                        : null
            };
        }

        return arguments;
    }

    private IExposedPlugin? FindInstalledPlugin(PluginInfo pluginInfo, bool requireLoaded = true)
        => FindInstalledPlugin(_pluginInterface.InstalledPlugins, pluginInfo.InternalName, requireLoaded);

    internal static IExposedPlugin? FindInstalledPlugin(IEnumerable<IExposedPlugin> installedPlugins, string internalName,
        bool requireLoaded = true)
    {
        IExposedPlugin? installedPlugin = null;
        foreach (IExposedPlugin plugin in installedPlugins)
        {
            if (!string.Equals(plugin.InternalName, internalName, StringComparison.OrdinalIgnoreCase))
                continue;

            if (plugin.IsLoaded)
                return plugin;

            installedPlugin ??= plugin;
        }

        return requireLoaded ? null : installedPlugin;
    }

    private bool IsPluginPresent(string internalName)
    {
        if (_pluginInterface.InstalledPlugins.Any(plugin => string.Equals(plugin.InternalName, internalName, StringComparison.OrdinalIgnoreCase)))
            return true;

        try
        {
            object pluginManager = DalamudReflector.GetPluginManager();
            if (pluginManager.GetType().GetProperty("InstalledPlugins")?.GetValue(pluginManager)
                is not System.Collections.IEnumerable installed)
                return false;

            foreach (object plugin in installed)
            {
                string? name = plugin.GetType().GetProperty("InternalName")?.GetValue(plugin) as string;
                if (string.Equals(name, internalName, StringComparison.OrdinalIgnoreCase))
                    return true;
            }
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Could not query PluginManager.InstalledPlugins for {Plugin}", internalName);
        }

        return false;
    }

    private bool TryRemoveLeftoverFiles(string internalName, out string? pluginDir)
    {
        pluginDir = GetPluginDirectory(internalName);
        if (pluginDir == null || !Directory.Exists(pluginDir))
            return true;

        if (IsPluginPresent(internalName))
            return true;

        try
        {
            ClearReadOnlyAttributes(pluginDir);
            Directory.Delete(pluginDir, recursive: true);
            _logger.LogInformation("Removed leftover {Plugin} files at {Path}", internalName, pluginDir);
            return !Directory.Exists(pluginDir);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Could not remove leftover {Plugin} files at {Path}", internalName, pluginDir);
            return false;
        }
    }

    private string? GetPluginDirectory(string internalName)
    {
        try
        {
            object pluginManager = DalamudReflector.GetPluginManager();
            object? directory = pluginManager.GetFoP("pluginDirectory");
            string? root = directory switch
            {
                DirectoryInfo info => info.FullName,
                string path => path,
                null => null,
                _ => directory.GetFoP("FullName") as string
            };
            if (string.IsNullOrEmpty(root))
                return null;

            return Path.Combine(root, internalName);
        }
        catch (Exception e)
        {
            _logger.LogDebug(e, "Could not resolve installed plugin directory for {Plugin}", internalName);
            return null;
        }
    }

    private static void ClearReadOnlyAttributes(string path)
    {
        var directory = new DirectoryInfo(path);
        if (!directory.Exists)
            return;

        directory.Attributes &= ~FileAttributes.ReadOnly;
        foreach (FileSystemInfo entry in directory.EnumerateFileSystemInfos("*", SearchOption.AllDirectories))
            entry.Attributes &= ~FileAttributes.ReadOnly;
    }

    private sealed record PluginInfo
    (
        string DisplayName,
        string InternalName,
        string Details,
        Uri WebsiteUri,
        Uri? DalamudRepositoryUri,
        string? ConfigCommand = null,
        string[]? MirrorUrls = null)
    {
        public IReadOnlyList<string> RepositoryUrls
        {
            get
            {
                if (DalamudRepositoryUri == null)
                    return [];

                if (MirrorUrls is { Length: > 0 })
                    return [DalamudRepositoryUri.ToString(), .. MirrorUrls];

                return [DalamudRepositoryUri.ToString()];
            }
        }
    }
}
