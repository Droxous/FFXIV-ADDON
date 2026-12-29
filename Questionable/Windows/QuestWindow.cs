using Dalamud.Interface.Utility;

namespace Questionable.Windows;

[RegisterSingleton]
internal sealed class QuestWindow : LWindow, IPersistableWindowConfig
{
    private const float ContentWidth = 350f;
    private const float MinimizedWidth = 300f;
    private const int QueuePage = 1;

    private static readonly Version PluginVersion = typeof(QuestionablePlugin).Assembly.GetName().Version!;
    private readonly ActiveQuestComponent _activeQuestComponent;
    private readonly ARealmRebornComponent _aRealmRebornComponent;
    private readonly IClientState _clientState;
    private readonly Configuration _configuration;
    private readonly CreationUtilsComponent _creationUtilsComponent;
    private readonly EventInfoComponent _eventInfoComponent;
    private readonly IFramework _framework;
    private readonly InteractionUiController _interactionUiController;
    private readonly TitleBarButton _minimizeButton;
    private bool _isMinimized;
    private readonly IObjectTable _objectTable;

    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly QuestController _questController;
    private readonly QuickAccessComponent _quickAccessComponent;
    private readonly RemainingTasksComponent _remainingTasksComponent;
    private readonly TerritoryData _territoryData;
    private readonly PluginConfigComponent _pluginConfigComponent;

    private readonly QueueComponent _queueComponent;
    private bool _wasRunning;
    private int _page;

    public QuestWindow(IDalamudPluginInterface pluginInterface,
        QuestController questController,
        IClientState clientState,
        IObjectTable objectTable,
        Configuration configuration,
        TerritoryData territoryData,
        ActiveQuestComponent activeQuestComponent,
        ARealmRebornComponent aRealmRebornComponent,
        EventInfoComponent eventInfoComponent,
        CreationUtilsComponent creationUtilsComponent,
        QuickAccessComponent quickAccessComponent,
        RemainingTasksComponent remainingTasksComponent,
        IFramework framework,
        InteractionUiController interactionUiController,
        ConfigWindow configWindow,
        JournalProgressWindow journalProgressWindow,
        QueueComponent queueComponent,
        PluginConfigComponent pluginConfigComponent)
        : base(TitleFor(configuration, isMinimized: false),
            ImGuiWindowFlags.AlwaysAutoResize | ImGuiWindowFlags.NoFocusOnAppearing)
    {
        _pluginInterface = pluginInterface;
        _questController = questController;
        _clientState = clientState;
        _objectTable = objectTable;
        _configuration = configuration;
        _territoryData = territoryData;
        _activeQuestComponent = activeQuestComponent;
        _aRealmRebornComponent = aRealmRebornComponent;
        _eventInfoComponent = eventInfoComponent;
        _creationUtilsComponent = creationUtilsComponent;
        _quickAccessComponent = quickAccessComponent;
        _remainingTasksComponent = remainingTasksComponent;
        _framework = framework;
        _interactionUiController = interactionUiController;
        _pluginConfigComponent = pluginConfigComponent;

        SizeConstraints = new WindowSizeConstraints
        {
            MinimumSize = new(320, 30),
            MaximumSize = default
        };
        RespectCloseHotkey = false;
        ShowCloseButton = true;
        AllowClickthrough = false;

        _minimizeButton = new()
        {
            Icon = FontAwesomeIcon.CompressAlt,
            Priority = TitleBarButtonPriority,
            IconOffset = TitleBarIconOffset,
            Click = _ =>
            {
                IsOpenAndUncollapsed = true;
                IsMinimized = !IsMinimized;
            },
            AvailableClickthrough = true
        };
        TitleBarButtons.Add(_minimizeButton);

        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.BookBookmark,
            IconOffset = TitleBarIconOffset,
            Click = _ => journalProgressWindow.ToggleOrUncollapse(),
            Priority = TitleBarButtonPriority,
            ShowTooltip = () => QstWidgets.Tooltip(_L("Journal Progress") + "\n" + _L("Quests, unlocks, allied societies and custom deliveries"))
        });

        TitleBarButtons.Add(new()
        {
            Icon = FontAwesomeIcon.Cog,
            IconOffset = TitleBarIconOffset,
            Click = _ => configWindow.IsOpenAndUncollapsed = true,
            Priority = TitleBarButtonPriority,
            ShowTooltip = () => QstWidgets.Tooltip(_L("Open settings"))
        });

        AddSponsorButton();

        _queueComponent = queueComponent;
        _queueComponent.OpenRequested += OnQueueRequested;
        _quickAccessComponent.Reload += OnReload;
        _questController.IsQuestWindowOpenFunction = () => IsOpen;
    }

    // The small window has no room for the version.
    private static string TitleFor(Configuration configuration, bool isMinimized) =>
        (configuration.Advanced.Debug ? "(!) " : "") + Brand.Name + (isMinimized ? "" : $" v{PluginVersion.ToString(4)}") + "###Questionable";

    public bool IsMinimized
    {
        get => _isMinimized;
        set
        {
            _isMinimized = value;
            WindowName = TitleFor(_configuration, value);
            _minimizeButton.Icon = value ? FontAwesomeIcon.ExpandAlt : FontAwesomeIcon.CompressAlt;
        }
    }

    public WindowConfig WindowConfig => _configuration.DebugWindowConfig;

    public void SaveWindowConfig() => _pluginInterface.SavePluginConfig(_configuration);

    public override void PreDraw()
    {
        base.PreDraw();
        ImGui.SetNextWindowContentSize(new Vector2((IsMinimized ? MinimizedWidth : ContentWidth) * ImGuiHelpers.GlobalScale, 0f));
    }

    public override void PreOpenCheck()
    {
        bool isRunning = _questController.IsRunning;

        if (isRunning && !_wasRunning)
            IsOpen = true;
        _wasRunning = isRunning;
    }

    public override bool DrawConditions()
    {
        if (!_configuration.IsPluginSetupComplete())
            return false;

        if (!_clientState.IsLoggedIn || _objectTable[0] == null || _clientState.IsPvPExcludingDen)
            return false;

        if (_configuration.General.HideInAllInstances && _territoryData.IsDutyInstance(_clientState.TerritoryType))
            return false;

        return true;
    }

    public override void DrawContent()
    {
        try
        {
            List<string> notices = [];
            string missing = _pluginConfigComponent.MissingRequiredPlugins();
            if (missing.Length != 0)
                notices.Add(_LF("Required plugins are missing: {0}. Install them on the Plugins page in settings.", missing));
            if (notices.Count != 0)
            {
                using Genesis.Widgets.CardScope card = QstWidgets.Card();
                ImGui.TextColored(QstTheme.Danger, _L("Notice"));
                foreach (string notice in notices)
                    ImGui.TextWrapped(notice);
            }

            _activeQuestComponent.DrawTitleBarPill(WindowName);
            if (IsMinimized)
            {
                _activeQuestComponent.Draw(true);
                return;
            }

            Genesis.Widgets.Segments("QuestWindowTabs", [_L("Now"), QueueLabel()], ref _page);
            if (_page == QueuePage)
                _queueComponent.Draw();
            else
                DrawNow();
        }
        catch (Exception e)
        {
            ImGui.TextColored(QstTheme.Danger, e.ToString());
        }
    }

    private void DrawNow()
    {
        _activeQuestComponent.Draw(false);
        _quickAccessComponent.Draw();
        if (_aRealmRebornComponent.ShouldDraw && QstWidgets.SavedSection(_L("A Realm Reborn"), "ARealmReborn"))
            _aRealmRebornComponent.Draw();

        if (_eventInfoComponent.ShouldDraw && QstWidgets.SavedSection(_L("Events"), "Events"))
            _eventInfoComponent.Draw();

        int tasks = _remainingTasksComponent.Tasks.Count;
        if ((_configuration.Advanced.Debug || _configuration.General.ShowRemainingTasks) && (tasks > 0 || _questController.IsRunning) &&
            QstWidgets.SavedSection(_L("Remaining tasks"), "RemainingTasks", tasks))
            _remainingTasksComponent.Draw();

        if (QstWidgets.SavedSection(_L("Target tools"), "PathTools", defaultOpen: false))
            _creationUtilsComponent.Draw();
    }

    private string QueueLabel()
    {
        int count = _questController.PriorityManager.Quests.Count;
        return _L("Priority Quests") + (count > 0 ? string.Create(CultureInfo.CurrentCulture, $" ({count})") : string.Empty);
    }

    private void OnQueueRequested(object? sender, EventArgs e)
    {
        IsOpenAndUncollapsed = true;
        IsMinimized = false;
        _page = QueuePage;
    }

    private void OnReload(object? sender, EventArgs e) => Reload();

    internal void Reload()
    {
        _questController.Reload();
        _ = _framework.RunOnTick(_interactionUiController.CheckOpenDialogues,
            TimeSpan.FromMilliseconds(200));
    }
}
