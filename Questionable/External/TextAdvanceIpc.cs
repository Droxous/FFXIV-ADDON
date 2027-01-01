using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Questionable.Controller.GameUi;

namespace Questionable.External;

[RegisterSingleton]
internal sealed class TextAdvanceIpc : Ipc, IDisposable
{
    public override string InternalName => "TextAdvance";
    public override bool IsReady() => IpcInvoke.SafeFunc(() =>
        {
            var _ = _isInExternalControl();
            return IsLoaded();
        }, fallback: false);
    private readonly Configuration _configuration;
    [EzIPC("DisableExternalControl")] private readonly Func<string, bool> _disableExternalControl = null!;
    [EzIPC("EnableExternalControl")] private readonly Func<string, ExternalTerritoryConfig, bool> _enableExternalControl = null!;
    private readonly IFramework _framework;
    [EzIPC("IsInExternalControl")] private readonly Func<bool> _isInExternalControl = null!;
    [EzIPC("IsEnabled")] private readonly Func<bool> _isEnabled = null!;
    private const string StopRequestsTag = "TextAdvance.StopRequests";
    private readonly HashSet<string> _stopRequests;
    private readonly IDalamudPluginInterface _pluginInterface;
    private static readonly TimeSpan PauseGrace = TimeSpan.FromSeconds(20);
    private readonly IChatGui _chatGui;
    private readonly MappingTheRealmIpc _mappingTheRealm;
    private readonly ICondition _condition;
    private readonly GameGuiAdapter _gameGui;
    private DateTime? _sceneSince;
    private DateTime? _handOverSince;
    private bool _warnedPaused;
    private DateTime? _pausedSince;
    private readonly EzIPCDisposalToken[] _disposalTokens;
    private readonly string _pluginName;
    private readonly QuestController _questController;
    private readonly IQuestGameState _gameState;
    private readonly QuestData _questData;
    private readonly TerritoryData _territoryData;
    private readonly IClientState _clientState;
    private readonly ILogger<TextAdvanceIpc> _logger;
    // Null while Questionable doesn't control it.
    private Request? _sent;
    private static readonly TimeSpan TryEvery = TimeSpan.FromSeconds(1);
    private DateTime _nextTry;

    public TextAdvanceIpc(IDalamudPluginInterface pluginInterface, IFramework framework,
        QuestController questController, Configuration configuration, IChatGui chatGui,
        MappingTheRealmIpc mappingTheRealm, ICondition condition, GameGuiAdapter gameGui, IQuestGameState gameState,
        QuestData questData, TerritoryData territoryData, IClientState clientState, ILogger<TextAdvanceIpc> logger)
    {
        _territoryData = territoryData;
        _clientState = clientState;
        _gameState = gameState;
        _questData = questData;
        _logger = logger;
        _chatGui = chatGui;
        _mappingTheRealm = mappingTheRealm;
        _condition = condition;
        _gameGui = gameGui;
        _framework = framework;
        _questController = questController;
        _configuration = configuration;
        _disposalTokens = EzIPC.Init(this, InternalName, SafeWrapper.None);
        _pluginName = pluginInterface.InternalName;
        _pluginInterface = pluginInterface;
        _stopRequests = pluginInterface.GetOrCreateData<HashSet<string>>(StopRequestsTag, () => []);
        _framework.Update += OnUpdate;
    }

    public void Dispose()
    {
        _framework.Update -= OnUpdate;
        if (_sent != null)
            IpcInvoke.TryOnFrameworkThread(_framework, () => _disableExternalControl(_pluginName));
        DisposeAll(_disposalTokens);
        _pluginInterface.RelinquishData(StopRequestsTag);
    }

    private void OnUpdate(IFramework framework)
    {
        Request? wanted = FindRequest();
        // After a run the player's own settings go first, so this doesn't change over directly.
        if (wanted == null || (_sent is { ForQuests: true } && !wanted.ForQuests))
        {
            ForgetPauses();
            GiveBack();
            return;
        }

        if (DateTime.Now < _nextTry)
        {
            // It didn't answer, or the player is using it.
        }
        else if (_sent != null)
        {
            // After a reload TextAdvance has forgotten it.
            if (EzThrottler.Throttle("TextAdvanceIpc.Check", 1000) &&
                IpcInvoke.SafeFunc<bool?>(() => _isInExternalControl(), fallback: null) == false)
                _sent = null;
            // Otherwise TextAdvance's own settings take over.
            else if (wanted != _sent)
            {
                if (Send(wanted))
                    _sent = wanted;
                else
                    _nextTry = DateTime.Now + TryEvery;
            }
        }
        else if (IsFree(wanted) && Send(wanted))
        {
            _sent = wanted;
            _logger.LogInformation("Took control of TextAdvance ({Request})", wanted);
        }
        else
            _nextTry = DateTime.Now + TryEvery;

        if (!wanted.ForQuests)
        {
            ForgetPauses();
            return;
        }

        WarnIfPaused();
        HandOverInCutscene();
    }

    private Request? FindRequest()
    {
        if (!_configuration.General.ConfigureTextAdvance)
            return null;

        bool skips = !_configuration.General.DontSkipCutscenes;
        if (!_questController.IsRunning && _questController.AutomationType == QuestController.EAutomationType.Manual)
        {
            return skips && _configuration.General.SkipInDuties && IsGroupDuty(_clientState.TerritoryType)
                ? new(ForQuests: false, Skips: true, Completes: false, Holds: false)
                : null;
        }

        QuestController.QuestProgress? progress = _questController.CurrentQuest;
        bool completes = CompletesQuestHere(progress?.FindStep(),
            progress?.Quest.Info is QuestInfo { CompletesInstantly: true }) ||
            (!_configuration.Advanced.PreventQuestCompletion && progress != null && OffersOtherTurnIn(progress));
        bool holds = progress?.FindStep()?.InteractionType == EInteractionType.SinglePlayerDuty && SceneJustStarted();
        return new(ForQuests: true, skips, completes, holds);
    }

    // Quest battles are story, and skipping their intro too early breaks them.
    private bool IsGroupDuty(uint territoryId) =>
        _territoryData.IsDutyInstance(territoryId) && !_territoryData.IsQuestBattleInstance(territoryId);

    // A missing TextAdvance must not throw from every framework update.
    private bool Send(Request request) =>
        IpcInvoke.SafeFunc(() => _enableExternalControl(_pluginName, CreateConfig(request)), fallback: false);

    // Turned on by the player, it already does what they set.
    private bool IsFree(Request request) => request.ForQuests
        ? IpcInvoke.SafeFunc<bool?>(() => _isInExternalControl(), fallback: null) == false
        : IpcInvoke.SafeFunc<bool?>(() => _isEnabled(), fallback: null) == false;

    private void GiveBack()
    {
        if (_sent == null ||
            (!IpcInvoke.SafeFunc(() => _disableExternalControl(_pluginName), fallback: false) &&
             IpcInvoke.SafeFunc<bool?>(() => _isInExternalControl(), fallback: null) != false))
            return;

        _sent = null;
        _logger.LogInformation("Gave TextAdvance control back");
    }

    private void ForgetPauses()
    {
        _handOverSince = null;
        _warnedPaused = false;
        _pausedSince = null;
    }

    // Skipping a quest battle's intro while it fades in cancels it, and the battle then never ends (2588).
    private unsafe bool SceneJustStarted()
    {
        bool playing = _condition[ConditionFlag.OccupiedInCutSceneEvent] &&
            !_condition[ConditionFlag.BetweenAreas] && !_condition[ConditionFlag.BetweenAreas51];
        _sceneSince = playing ? _sceneSince ?? DateTime.Now : null;
        bool fading = _gameGui.TryGetAddonByName("FadeMiddle", out AtkUnitBase* fade) && fade->IsVisible;
        return HoldsSkip(DateTime.Now - _sceneSince, fading);
    }

    internal static bool HoldsSkip(TimeSpan? playing, bool fading) =>
        fading || playing is not { } time || time < TimeSpan.FromSeconds(3);

    // TextAdvance never presses Hand Over while Dalamud hides plugin windows in a cutscene (2213).
    private unsafe void HandOverInCutscene()
    {
        if (_sent == null || _stopRequests.Count > 0 || !_pluginInterface.UiBuilder.CutsceneActive ||
            !_gameGui.TryGetAddonByName("Request", out AddonRequest* request) ||
            !AddonUtils.IsAddonReady(&request->AtkUnitBase) ||
            request->HandOverButton == null || !request->HandOverButton->IsEnabled)
        {
            _handOverSince = null;
            return;
        }

        _handOverSince ??= DateTime.Now;
        if (!PressesHandOver(DateTime.Now - _handOverSince.Value))
            return;

        _handOverSince = null;
        _logger.LogInformation("Pressing Hand Over in a cutscene");
        new AddonMaster.Request((nint)request).HandOver();
    }

    // TextAdvance goes first: with windows shown in cutscenes it does press.
    internal static bool PressesHandOver(TimeSpan enabled) => enabled >= TimeSpan.FromSeconds(1);

    // Another plugin can pause TextAdvance even while Questionable controls it.
    private void WarnIfPaused()
    {
        // MappingTheRealm and teleports pause TextAdvance briefly.
        string[] pausers = _stopRequests.Count == 0
            ? []
            : OutsidePausers([.. _stopRequests],
                [.. _pluginInterface.InstalledPlugins.Select(x => (x.InternalName, x.Name))]);
        bool paused = pausers.Length > 0 && _mappingTheRealm.GetPathing() != true;
        if (!paused)
        {
            _pausedSince = null;
            _warnedPaused = false;
            return;
        }

        _pausedSince ??= DateTime.Now;
        if (_warnedPaused || DateTime.Now - _pausedSince < PauseGrace)
            return;

        _warnedPaused = true;
        _logger.LogWarning("TextAdvance is paused by {Plugins}", string.Join(", ", pausers));
        _chatGui.Print(_LF("TextAdvance is paused by {0}, so quests won't be accepted or turned in.", string.Join(", ", pausers)),
            CommandHandler.MessageTag, CommandHandler.TagColor);
    }

    // Knightshopper and Lifestream pause TextAdvance while they work.
    internal static string[] OutsidePausers(IEnumerable<string> names, IReadOnlyList<(string InternalName, string Name)> installed) =>
    [
        .. names.Where(name => !QuestReporter.TrackedPlugins.Contains(
            installed.FirstOrDefault(x => x.Name == name || x.InternalName == name).InternalName ?? name,
            StringComparer.OrdinalIgnoreCase))
    ];

    // A middle step's talk would otherwise turn in another finished quest.
    internal static bool CompletesQuestHere(QuestStep? step, bool completesInstantly) =>
        step == null || step.InteractionType == EInteractionType.CompleteQuest || step.TurnInQuestId != null ||
        (step.InteractionType == EInteractionType.AcceptQuest && completesInstantly);

    // The NPC offers a finished quest first, so without this the talk waits forever (256 with 320).
    private bool OffersOtherTurnIn(QuestController.QuestProgress progress) =>
        progress.FindStep()?.DataId is { } npc &&
        OffersOtherTurnIn(npc, _gameState.NormalQuests.Where(x => x.Sequence == 255 && !progress.Quest.Id.Equals(new QuestId(x.QuestId)))
            .Select(x => _questData.TryGetQuestInfo(new QuestId(x.QuestId), out IQuestInfo? info) ? info : null).OfType<QuestInfo>());

    // A society daily stays with the dailies run, which hands it in itself.
    internal static bool OffersOtherTurnIn(uint npc, IEnumerable<QuestInfo> finished) =>
        finished.Any(x => x.TargetEnd == npc && x.AlliedSociety == EAlliedSociety.None);

    // Without a run the quests stay with the player.
    internal static ExternalTerritoryConfig CreateConfig(Request request) => new()
    {
        EnableQuestAccept = request.ForQuests,
        EnableQuestComplete = request.Completes,
        EnableRewardPick = false,
        EnableRequestHandin = request.ForQuests,
        EnableCutsceneEsc = request.Skips && !request.Holds,
        EnableCutsceneSkipConfirm = request.Skips,
        EnableTalkSkip = request.Skips,
        EnableRequestFill = request.ForQuests,
        EnableAutoInteract = false
    };

    internal sealed record Request(bool ForQuests, bool Skips, bool Completes, bool Holds);

    internal sealed class ExternalTerritoryConfig
    {
        public bool? EnableQuestAccept;
        public bool? EnableQuestComplete;
        public bool? EnableRewardPick;
        public bool? EnableRequestHandin;
        public bool? EnableCutsceneEsc;
        public bool? EnableCutsceneSkipConfirm;
        public bool? EnableTalkSkip;
        public bool? EnableRequestFill;
        public bool? EnableAutoInteract;
    }
}
