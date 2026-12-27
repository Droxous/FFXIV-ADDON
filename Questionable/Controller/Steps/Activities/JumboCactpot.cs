// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;

namespace Questionable.Controller.Steps.Activities;

// Collects last week's Jumbo Cactpot prizes at the cashier, or buys this week's three tickets at the broker.
internal static class JumboCactpot
{
    internal const uint Broker = 1010446;
    internal const uint Cashier = 1010451;

    internal sealed record Task(uint Npc) : ITask
    {
        public override string ToString() => Npc == Cashier ? "JumboCactpotPrize" : "JumboCactpotTickets";
    }

    internal sealed unsafe class Executor(
        GameFunctions gameFunctions,
        ICondition condition,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private const string InputName = "LotteryWeeklyInput";
        private const int Tickets = 3;
        private static readonly TimeSpan Limit = TimeSpan.FromMinutes(2);
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private int _talks;
        private int _bought;
        private bool _typed;

        protected override bool Start()
        {
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            _talks = _bought = 0;
            _typed = false;
            return true;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddSeconds(1);

            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LE("The Jumbo Cactpot didn't go on."));

            if (Answer())
                return ETaskResult.StillRunning;

            if (condition[ConditionFlag.OccupiedInEvent] || condition[ConditionFlag.OccupiedInQuestEvent])
                return ETaskResult.StillRunning;

            // Some brokers sell one ticket each time they are asked.
            if (_bought >= Tickets || _talks > (Task.Npc == Cashier ? 0 : _bought))
            {
                logger.LogInformation("Done with {Task}, {Count} tickets bought", Task, _bought);
                return ETaskResult.TaskComplete;
            }

            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else if (gameFunctions.InteractWith(Task.Npc))
            {
                _talks++;
                _nextTry = DateTime.Now.AddSeconds(2.5);
            }

            return ETaskResult.StillRunning;
        }

        private bool Answer()
        {
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
            {
                yesno.Yes();
                if (_typed)
                    _bought++;
                _typed = false;
                return true;
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.LotteryWeeklyRewardList>(out var prizes) && prizes.IsAddonReady)
            {
                prizes.Close();
                return true;
            }

            if (GenericHelpers.TryGetAddonByName(InputName, out AtkUnitBase* input) && input->IsVisible && input->IsReady)
            {
                input->FireCallbackInt(Random.Shared.Next(10000));
                _typed = true;
                return true;
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectString>(out var menu) && menu.IsAddonReady)
            {
                menu.Entries[Pick(Task.Npc, menu.Entries.Length)].Select();
                return true;
            }

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.Talk>(out var talk) && talk.IsAddonReady)
            {
                talk.Click();
                return true;
            }

            return false;
        }

        // The broker's menu has six entries, and one less without the first, which buys a ticket.
        internal static int Pick(uint npc, int entries) => npc == Broker && entries < 6 ? entries - 1 : 0;

        public void StopNow()
        {
            if (GenericHelpers.TryGetAddonByName(InputName, out AtkUnitBase* input) && input->IsVisible)
                input->Close(fireCallback: true);
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
