// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Callback = ECommons.Automation.Callback;

namespace Questionable.Controller.GameUi;

// Takes the levequest a running quest asks for. The levemete can offer it right after the quest, when no step is waiting for it.
[RegisterSingleton]
internal sealed class TrialLeveWindow : IDisposable
{
    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(700);
    private readonly QuestController _questController;
    private readonly ICondition _condition;
    private readonly IFramework _framework;
    private readonly ILogger<TrialLeveWindow> _logger;
    private DateTime _nextTry;

    public TrialLeveWindow(QuestController questController, ICondition condition, IFramework framework, ILogger<TrialLeveWindow> logger)
    {
        _questController = questController;
        _condition = condition;
        _framework = framework;
        _logger = logger;
        _framework.Update += Update;
    }

    public void Dispose() => _framework.Update -= Update;

    private void Update(IFramework framework)
    {
        if (DateTime.Now < _nextTry)
            return;

        _nextTry = DateTime.Now + Every;
        if (_questController is { IsRunning: true, CurrentQuest: { } current } && TrialLeves.Of(current.Quest.Id) is { } leve)
            Answer(leve);
    }

    private unsafe void Answer(uint leve)
    {
        bool isAccepted = LeveFunctions.IsAccepted(leve);
        if (isAccepted && LeveFunctions.IsDone(leve) && _condition[ConditionFlag.BoundByDuty])
        {
            // The way back to the levemete, where the quest goes on.
            if (YesNoWindow.TryGet(out var yesno))
                yesno.Yes();
            return;
        }

        if (!GenericHelpers.TryGetAddonByName("GuildLeve", out AtkUnitBase* window) || !window->IsVisible || !window->IsReady)
            return;

        if (isAccepted)
        {
            window->Close(fireCallback: true);
            return;
        }

        AgentLeveQuest* agent = AgentLeveQuest.Instance();
        if (agent != null && agent->LeveRowId == leve &&
            GenericHelpers.TryGetAddonMaster<AddonMaster.JournalDetail>(out var detail) && detail.IsAddonReady)
        {
            _logger.LogInformation("Taking the levequest {Leve} for the quest", leve);
            detail.AcceptMap();
        }
        else
            Callback.Fire(window, true, 13, 0, (int)leve);
    }
}
