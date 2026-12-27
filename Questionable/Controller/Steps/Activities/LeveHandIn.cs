// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Leve = Questionable.Data.LeveBook.Leve;
using static Questionable.Functions.LeveFunctions;

namespace Questionable.Controller.Steps.Activities;

// Hands in what finished leves want, or takes the reward for gathering.
internal static class LeveHandIn
{
    // All for the same client.
    internal sealed record Task(IReadOnlyList<Leve> Leves) : ITask
    {
        public override string ToString() => $"HandInLeves({Leves.Count})";
    }

    internal static bool IsReady(Leve leve) =>
        IsAccepted(leve.Id) && (leve.ItemId == 0 ? IsDone(leve.Id) : Inventory.Count(leve.ItemId) >= leve.Amount);

    internal sealed unsafe class Executor(
        LeveFunctions leves,
        GameFunctions gameFunctions,
        ICondition condition,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(75);
        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private int _left;

        protected override bool Start()
        {
            _left = Task.Leves.Count(IsReady);
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            return _left > 0;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddMilliseconds(600);

            int left = Task.Leves.Count(IsReady);
            if (left != _left)
            {
                logger.LogInformation("{Left} leves left to hand in", left);
                _left = left;
                _giveUpAt = DateTime.Now + Limit;
            }

            if (DateTime.Now > _giveUpAt)
            {
                StopNow();
                if (left > 0)
                    throw new TaskException(_LF("The levequest '{0}' couldn't be handed in.", Task.Leves.First(IsReady).Name));
                return ETaskResult.TaskComplete;
            }

            if (Answer(left))
                return ETaskResult.StillRunning;

            if (condition[ConditionFlag.Mounted])
            {
                gameFunctions.Unmount();
                return ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.OccupiedInEvent] || condition[ConditionFlag.OccupiedInQuestEvent])
                return ETaskResult.StillRunning;

            if (left == 0)
                return ETaskResult.TaskComplete;

            gameFunctions.InteractWith(Task.Leves[0].Client.DataId);
            _nextTry = DateTime.Now.AddSeconds(2);
            return ETaskResult.StillRunning;
        }

        private bool Answer(int left)
        {
            if (GenericHelpers.TryGetAddonMaster<AddonMaster.JournalResult>(out var result) && result.IsAddonReady)
                result.Complete();
            // High quality goods are asked about.
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
                yesno.Yes();
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectIconString>(out var list) && list.IsAddonReady)
            {
                int entry = Array.FindIndex(list.Entries, x => Task.Leves.Any(y => IsReady(y) && x.Text.Trim() == y.Name.Trim()));
                if (entry < 0)
                    Close("SelectIconString");
                else
                    list.Entries[entry].Select();
            }
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectString>(out var menu) && menu.IsAddonReady)
                menu.Entries[Pick([.. menu.Entries.Select(x => x.Text)], left)].Select();
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.Talk>(out var talk) && talk.IsAddonReady)
                talk.Click();
            else
                return false;
            return true;
        }

        // A levemete's menu has an entry for the reward. A client asks whether to hand in more of the same: yes or no.
        private int Pick(string[] entries, int left)
        {
            int reward = Array.FindIndex(entries, x => IsSame(x, leves.TextOf(EMenu.Reward)));
            if (reward >= 0 && left > 0 && Task.Leves[0].ItemId == 0)
                return reward;
            return entries.Length == 2 && HasMore ? 0 : entries.Length - 1;
        }

        private bool HasMore => Task.Leves.Any(x => x.ItemId != 0 && IsReady(x));

        public void StopNow()
        {
            Close("SelectIconString");
            Close("SelectString");
        }

        private static void Close(string name)
        {
            if (GenericHelpers.TryGetAddonByName(name, out AtkUnitBase* window) && window->IsVisible)
                window->Close(fireCallback: true);
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
