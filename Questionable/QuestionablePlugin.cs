using PunishLib;
using Questionable.AutoGen;
using WrathCombo.API;

namespace Questionable;

public sealed class QuestionablePlugin(
    IDalamudPluginInterface pluginInterface,
    IClientState clientState,
    IDutyState dutyState,
    ITargetManager targetManager,
    IFramework framework,
    IGameGui gameGui,
    IDataManager dataManager,
    ISigScanner sigScanner,
    IObjectTable objectTable,
    IPluginLog pluginLog,
    ICondition condition,
    IChatGui chatGui,
    ICommandManager commandManager,
    IAddonLifecycle addonLifecycle,
    IContextMenu contextMenu,
    IToastGui toastGui,
    IGameInteropProvider gameInteropProvider,
    ITextureProvider textureProvider,
    ISeStringEvaluator seStringEvaluator,
    IFateTable fateTable,
    IDtrBar dtrBar) : IAsyncDalamudPlugin
{
    private readonly PluginLifetime _lifetime = new();
    private readonly CancellationTokenSource _buildCancel = new();
#pragma warning disable CA2213 // PluginLifetime disposes these.
    private DalamudInitializer? _initializer;
    private QuestController? _questController;
    private PathDataUpdater? _pathDataUpdater;
#pragma warning restore CA2213
    private Configuration? _runtimeConfiguration;
    private bool _ecommonsInitialized;
    private readonly Stopwatch _loadClock = new();
    private readonly List<string> _loadStages = [];

    public Task LoadAsync(CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(pluginInterface);
        ArgumentNullException.ThrowIfNull(chatGui);
        _ = BuildInBackground();
        return Task.CompletedTask;
    }

    private async Task BuildInBackground()
    {
        try
        {
            // Dalamud warns against blocking LoadAsync's thread.
            await _lifetime.InitializeAsync(
                () => Task.Run(BuildAndInitialize, _buildCancel.Token), StopEventSourcesAsync, ReleaseGlobals,
                e => pluginLog.Error(e, "Unable to finish plugin cleanup"), _buildCancel.Token).ConfigureAwait(false);
        }
        catch (Exception) when (_buildCancel.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            pluginLog.Error(e, "Unable to load plugin");
            try
            {
                chatGui.PrintError(_L("Unable to load plugin, check /xllog for details"), Brand.Name);
            }
            catch
            {
                // Reporting a load failure must not hide it from the log above.
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        await _buildCancel.CancelAsync().ConfigureAwait(false);
        await _lifetime.DisposeAsync().ConfigureAwait(false);
        _buildCancel.Dispose();
    }

    private async ValueTask StopEventSourcesAsync()
    {
        var initializer = Interlocked.Exchange(ref _initializer, null);
        var questController = Interlocked.Exchange(ref _questController, null);
        try
        {
            // Stop background work before its dependencies are disposed.
#pragma warning disable CA1849 // Only cancel here; it is disposed once events have stopped.
            Interlocked.Exchange(ref _pathDataUpdater, null)?.Dispose();
#pragma warning restore CA1849
        }
        finally
        {
            if (!framework.IsFrameworkUnloading && (initializer != null || questController != null))
            {
                try
                {
                    await framework.RunOnFrameworkThread(() =>
                    {
                        try
                        {
                            initializer?.Dispose();
                        }
                        finally
                        {
                            questController?.Shutdown();
                        }
                    }).ConfigureAwait(false);
                }
                catch
                {
                    // Dispatch can fail during shutdown; still detach the events.
                    initializer?.Dispose();
#pragma warning disable CA2219 // PluginLifetime logs this and still cleans up.
                    throw;
#pragma warning restore CA2219
                }
            }
            else
                initializer?.Dispose();
        }
    }

    private void ReleaseGlobals()
    {
        try
        {
            if (Interlocked.Exchange(ref _runtimeConfiguration, null) is { } configuration)
                Configuration.ClearRuntime(configuration);
        }
        finally
        {
            if (_ecommonsInitialized)
            {
                _ecommonsInitialized = false;
                ECommonsMain.Dispose();
            }
        }
    }

    private bool IsOriginalLoaded() =>
        pluginInterface.InstalledPlugins.Any(x => x.InternalName == ConfigImport.OriginalPlugin && x.IsLoaded);

    private void ImportSettings()
    {
        try
        {
            if (ConfigImport.Run(pluginInterface.ConfigFile, typeof(QuestionablePlugin).Assembly.GetName().Name!))
                pluginLog.Information("Took over the settings of {Plugin}", ConfigImport.OriginalPlugin);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            pluginLog.Warning(e, "Couldn't take over the settings of {Plugin}", ConfigImport.OriginalPlugin);
        }
    }

    private void BuildAndInitialize()
    {
        // Both register the same command and IPC names, and would fight over the character.
        if (IsOriginalLoaded())
        {
            pluginLog.Warning("{Plugin} is loaded, so nothing was started", ConfigImport.OriginalPlugin);
            chatGui.PrintError($"{Brand.Name} replaces {ConfigImport.OriginalPlugin}, and both can't run at once. Turn {ConfigImport.OriginalPlugin} off in /xlplugins, then turn {Brand.Name} off and on again.", Brand.Name);
            return;
        }

        long loadStart = Stopwatch.GetTimestamp();
        _loadClock.Restart();
        ECommonsMain.Init(pluginInterface, this, Module.DalamudReflector);
        _ecommonsInitialized = true;
        WrathIPCWrapper.Init(pluginInterface);
        PunishLibMain.Init(pluginInterface, Brand.Name, new AboutPlugin()
        {
            Developer = Brand.Authors,
        });
        LoadStage("ECommons");

        HashSet<string> namespaces = typeof(QuestionablePlugin).Assembly.GetTypes()
            .Select(x => x.Namespace).OfType<string>().ToHashSet();
        ServiceCollection serviceCollection = [];
        serviceCollection.AddLogging(builder => builder.SetMinimumLevel(LogLevel.Trace)
            .ClearProviders()
            .AddDalamudLogger(pluginLog, t => LogCategory(t, namespaces)));
        serviceCollection.AddSingleton(_ => new RecentLog(t => LogCategory(t, namespaces)));
        serviceCollection.AddSingleton<ILoggerProvider>(x => x.GetRequiredService<RecentLog>());

        // Injectio can't discover these.
        serviceCollection.AddSingleton<IAsyncDalamudPlugin>(this);
        serviceCollection.AddSingleton(pluginInterface);
        serviceCollection.AddSingleton(clientState);
        serviceCollection.AddSingleton(dutyState);
        serviceCollection.AddSingleton(targetManager);
        serviceCollection.AddSingleton(framework);
        serviceCollection.AddSingleton(gameGui);
        serviceCollection.AddSingleton(dataManager);
        serviceCollection.AddSingleton(sigScanner);
        serviceCollection.AddSingleton(objectTable);
        serviceCollection.AddSingleton(pluginLog);
        serviceCollection.AddSingleton(condition);
        serviceCollection.AddSingleton(chatGui);
        serviceCollection.AddSingleton(commandManager);
        serviceCollection.AddSingleton(addonLifecycle);
        serviceCollection.AddSingleton(contextMenu);
        serviceCollection.AddSingleton(toastGui);
        serviceCollection.AddSingleton(gameInteropProvider);
        serviceCollection.AddSingleton(textureProvider);
        serviceCollection.AddSingleton(seStringEvaluator);
        serviceCollection.AddSingleton(fateTable);
        serviceCollection.AddSingleton(dtrBar);
        serviceCollection.AddSingleton(new WindowSystem(nameof(Questionable)));

        ImportSettings();
        var savedConfig = (Configuration?)pluginInterface.GetPluginConfig();
        if (savedConfig != null && savedConfig.Version != Configuration.PluginConfigVersion)
        {
            pluginInterface.ConfigFile.CopyTo(Path.ChangeExtension(pluginInterface.ConfigFile.FullName, ".json.bak"), overwrite: true);
            savedConfig.Version = Configuration.PluginConfigVersion;
        }

        var configuration = savedConfig ?? new Configuration();

        if (savedConfig == null)
            configuration.WhatsNewVersion = WhatsNew.Current;

        if (!configuration.AutoRedeemOffResetApplied)
        {
            configuration.ResetAutoRedeem();
            configuration.AutoRedeemOffResetApplied = true;
            pluginInterface.SavePluginConfig(configuration);
        }

        if (!configuration.ProblemStopApplied)
        {
            configuration.KeepProblemStop();
            configuration.ProblemStopApplied = true;
            pluginInterface.SavePluginConfig(configuration);
        }

        if (!configuration.ClaimMailOnApplied)
        {
            configuration.TurnOnClaimMail();
            configuration.ClaimMailOnApplied = true;
            pluginInterface.SavePluginConfig(configuration);
        }

        // Quest reports go to the original authors' server, which can't use results from a fork.
        configuration.Reports.Share = false;
        configuration.Reports.ShowCounts = false;

        serviceCollection.AddSingleton(configuration);
        _runtimeConfiguration = configuration;
        Configuration.InitializeRuntime(configuration);
        Genesis.Theme.Choice = configuration.General.SelectedTheme
            ?? (configuration.General.UseDalamudTheme ? Genesis.ThemeChoice.Dalamud : Genesis.ThemeChoice.Kage);
        Genesis.Theme.LoadTitleFont(pluginInterface.UiBuilder);
        LocalizeShortcut.Initialize(configuration, dataManager, clientState);

        serviceCollection.AddQuestionable();

        serviceCollection.AddSingleton(sp =>
            new QuestGameData(sp.GetRequiredService<IDataManager>().GameData));

        // Must be the same instance as IQuestValidator.
        serviceCollection.AddSingleton<IQuestValidator>(sp => sp.GetRequiredService<JsonSchemaValidator>());

        // Breaks the QuestController <-> MovementController constructor cycle.
        serviceCollection.AddSingleton(sp => new Lazy<QuestController>(sp.GetRequiredService<QuestController>));
        // Breaks the CharacterRun <-> Planner cycle.
        serviceCollection.AddSingleton(sp => new Lazy<Planner>(sp.GetRequiredService<Planner>));
        // Breaks the MovementController <-> operation providers cycle.
        serviceCollection.AddSingleton(sp =>
            new Lazy<OperationCoordinator>(sp.GetRequiredService<OperationCoordinator>));

        var serviceProvider = serviceCollection.BuildServiceProvider();
        _lifetime.SetServices(serviceProvider);
        LoadStage("settings and container");
        Initialize(serviceProvider);
        LoadStage("everything else");
        pluginLog.Information("Loaded in {Total} ms: {Stages}",
            (long)Stopwatch.GetElapsedTime(loadStart).TotalMilliseconds, string.Join(", ", _loadStages));
        _loadStages.Clear();
    }

    private void LoadStage(string name)
    {
        _loadStages.Add(string.Create(CultureInfo.InvariantCulture, $"{name} {_loadClock.ElapsedMilliseconds} ms"));
        _loadClock.Restart();
    }


    private void Initialize(IServiceProvider serviceProvider)
    {
        serviceProvider.GetRequiredService<QuestData>();
        LoadStage("quest data");
        serviceProvider.GetRequiredService<TerritoryData>();
        LoadStage("territory data");
        serviceProvider.GetRequiredService<JsonSchemaValidator>();
        LoadStage("schemas");
        serviceProvider.GetRequiredService<QuestValidator>();
        LoadStage("validators");
        // Before the registry loads: it discards a bundle from an older version.
        _pathDataUpdater = serviceProvider.GetRequiredService<PathDataUpdater>();
        LoadStage("path updater");
        serviceProvider.GetRequiredService<QuestRegistry>().Reload(projectInBackground: true);
        LoadStage("quest paths");
        serviceProvider.GetRequiredService<QuestBattleConfigComponent>().Reload();
        serviceProvider.GetRequiredService<ProfileController>();
        _questController = serviceProvider.GetRequiredService<QuestController>();
        serviceProvider.GetRequiredService<CharacterRun>();
        serviceProvider.GetRequiredService<RetainerPass>();
        serviceProvider.GetRequiredService<RunKeeper>();
        serviceProvider.GetRequiredService<Planner>();
        serviceProvider.GetRequiredService<SafetyNet>();
        serviceProvider.GetRequiredService<Reconnect>();
        serviceProvider.GetRequiredService<PlanSchedule>();
        serviceProvider.GetRequiredService<ServerBarStatus>();
        serviceProvider.GetRequiredService<MobSightings>();
        serviceProvider.GetRequiredService<OwnPlugins>();
        serviceProvider.GetRequiredService<PluginSwitch>();
        serviceProvider.GetRequiredService<NavigationSwap>();
        serviceProvider.GetRequiredService<TrialLeveWindow>();
        serviceProvider.GetRequiredService<ErrorZip>();
        serviceProvider.GetRequiredService<BossModPresetCleanup>();
        // Resolve now, so unloading never reaches into a disposed container.
        _ = serviceProvider.GetRequiredService<Lazy<OperationCoordinator>>().Value;
        serviceProvider.GetRequiredService<CommandHandler>();
        serviceProvider.GetRequiredService<ContextMenuController>();
        serviceProvider.GetRequiredService<CraftworksSupplyController>();
        serviceProvider.GetRequiredService<CreditsController>();
        serviceProvider.GetRequiredService<HelpUiController>();
        serviceProvider.GetRequiredService<PointMenuHandler>();
        serviceProvider.GetRequiredService<HousingSelectBlockHandler>();
        serviceProvider.GetRequiredService<RewardPickHandler>();
        serviceProvider.GetRequiredService<YesNoChoiceHandler>();
        serviceProvider.GetRequiredService<DialogueChoiceHandler>();
        serviceProvider.GetRequiredService<ChocoboNamingController>();
        serviceProvider.GetRequiredService<ActiveTimeManeuver>();
        serviceProvider.GetRequiredService<QuestionableIpc>();
        _initializer = serviceProvider.GetRequiredService<DalamudInitializer>();
        serviceProvider.GetRequiredService<TextAdvanceIpc>();
        serviceProvider.GetRequiredService<YesAlreadyIpc>();
        serviceProvider.GetRequiredService<PandorasBoxIpc>();
        serviceProvider.GetRequiredService<GatherChillAssist>();

        _pathDataUpdater.CheckForUpdates();
    }

    // Categories use dots for nested types too, so cut only the namespace: Craft.Executor, not Executor.
    private static string LogCategory(string category, HashSet<string> namespaces)
    {
        for (int i = category.LastIndexOf('.'); i > 0; i = category.LastIndexOf('.', i - 1))
        {
            if (namespaces.Contains(category[..i]))
                return category[(i + 1)..];
        }

        return category[(category.LastIndexOf('.') + 1)..];
    }
}
