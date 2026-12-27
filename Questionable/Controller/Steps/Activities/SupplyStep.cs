// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Callback = ECommons.Automation.Callback;
using ECommons.ExcelServices;
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Reads the day's supply missions at the officer, or hands in the one for the current job.
internal static class SupplyStep
{
    // Job null: only look at the list.
    internal sealed record Task(uint Officer, Job? Job = null) : ITask
    {
        public override string ToString() => Job == null ? "ReadSupplyMissions" : $"HandInSupplies({Job})";
    }

    internal sealed unsafe class Executor(
        SupplyList supplies,
        IDataManager dataManager,
        GameFunctions gameFunctions,
        ICondition condition,
        ILogger<Executor> logger) : NpcTalk<Task>(gameFunctions, condition)
    {
        private const string ListName = "GrandCompanySupplyList";
        private const string RewardName = "GrandCompanySupplyReward";
        private const string RequestName = "Request";
        private static readonly TimeSpan AskAgain = TimeSpan.FromSeconds(3);
        private DateTime _nextAsk;
        private int _before;
        private bool _read;

        protected override uint Npc => Task.Officer;
        protected override string Entry => OfficerText.Of(dataManager, OfficerText.EEntry.Supply);
        protected override string[] Windows => [RequestName, RewardName, ListName];

        private SupplyList.Mission? Mission => supplies.Today?.FirstOrDefault(x => x.Job == Task.Job);

        protected override bool Start()
        {
            _read = false;
            _nextAsk = DateTime.MinValue;
            _before = Mission is { } mission ? Inventory.Count(mission.ItemId) : 0;
            return base.Start();
        }

        protected override bool IsDone() => Task.Job == null
            ? _read
            : Mission is not { IsOpen: true } mission || Inventory.Count(mission.ItemId) <= _before - mission.Count;

        protected override bool Work()
        {
            // TextAdvance fills it in and hands it over.
            if (Find(RequestName) != null)
                return true;

            if (Find(RewardName) is var reward && reward != null)
            {
                new AddonMaster.GrandCompanySupplyReward((nint)reward).Deliver();
                return true;
            }

            AtkUnitBase* list = Find(ListName);
            if (list == null)
                return false;

            _read = supplies.Read();
            if (!_read || Task.Job is not { } job || IsDone() || DateTime.Now < _nextAsk)
                return true;

            int tab = SupplyList.IsSupply(job) ? 0 : 1;
            if (AgentGrandCompanySupply.Instance()->SelectedTab != tab)
            {
                Callback.Fire(list, true, 0, tab, Callback.ZeroAtkValue);
                return true;
            }

            _nextAsk = DateTime.Now + AskAgain;
            Callback.Fire(list, true, 1, SupplyList.IndexOf(job), Callback.ZeroAtkValue);
            return true;
        }

        protected override void End()
        {
            if (Task.Job is not { } job)
            {
                if (!_read)
                    throw new TaskException(_LE("The officer's list of missions couldn't be read."));
                return;
            }

            if (!IsDone())
                throw new TaskException(_LE("The supplies for {0} couldn't be handed in.", job));
            supplies.Close(job);
            logger.LogInformation("Handed in the supplies for {Job}", job);
        }
    }
}
