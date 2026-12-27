// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Callback = ECommons.Automation.Callback;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Applies for the next rank at the own Grand Company.
internal static class Promotion
{
    internal sealed record Task(uint Officer) : ITask
    {
        public override string ToString() => "Promotion";
    }

    internal sealed unsafe class Executor(
        IDataManager dataManager,
        GameFunctions gameFunctions,
        ICondition condition,
        ILogger<Executor> logger) : NpcTalk<Task>(gameFunctions, condition)
    {
        private const string WindowName = "GrandCompanyRankUp";
        private byte _rank;

        protected override uint Npc => Task.Officer;
        protected override string Entry => OfficerText.Of(dataManager, OfficerText.EEntry.Promotion);
        protected override string[] Windows => [WindowName];

        protected override bool Start()
        {
            _rank = CompanyRanks.Rank;
            return base.Start();
        }

        protected override bool IsDone() => CompanyRanks.Rank > _rank;

        protected override bool Work()
        {
            AtkUnitBase* window = Find(WindowName);
            if (window == null)
                return false;

            Callback.Fire(window, updateState: true, 0);
            return true;
        }

        protected override void End()
        {
            if (!IsDone())
                throw new NeedsPlayerException(_LE("The officer didn't promote you. Apply yourself once."));
            logger.LogInformation("Promoted to rank {Rank}", CompanyRanks.Rank);
        }
    }
}
