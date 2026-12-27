// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;

namespace Questionable.Controller.Steps.Activities;

// Takes a timeworn map out of its bottle, so it shows where the treasure is.
internal static class MapDecipher
{
    internal sealed record Task(TreasureMaps.Map Map) : ITask
    {
        public override string ToString() => $"Decipher({Map.Name})";
    }

    internal sealed unsafe class Executor(
        TreasureMaps maps,
        GameFunctions gameFunctions,
        ICondition condition) : TaskExecutor<Task>
    {
        private const uint Decipher = 19;
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
        private DateTime _giveUpAt;
        private DateTime _nextTry;

        protected override bool Start()
        {
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            return maps.Open == null;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry || condition[ConditionFlag.Casting])
                return ETaskResult.StillRunning;
            _nextTry = DateTime.Now.AddSeconds(1);

            if (maps.Open != null)
                return ETaskResult.TaskComplete;
            if (DateTime.Now > _giveUpAt)
                throw new TaskException(_LF("{0} couldn't be deciphered.", Task.Map.Name));

            if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectYesno>(out var yesno) && yesno.IsAddonReady)
                yesno.Yes();
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.SelectIconString>(out var list) && list.IsAddonReady)
            {
                int entry = Array.FindIndex(list.Entries, x => x.Text.Contains(Task.Map.Name, StringComparison.OrdinalIgnoreCase));
                if (entry < 0 && list.Entries.Length > 2)
                    throw new TaskException(_LF("{0} couldn't be deciphered.", Task.Map.Name));
                list.Entries[Math.Max(0, entry)].Select();
                _nextTry = DateTime.Now.AddSeconds(2);
            }
            else if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else if (!gameFunctions.IsOccupied())
            {
                ActionManager.Instance()->UseAction(ActionType.GeneralAction, Decipher);
                _nextTry = DateTime.Now.AddSeconds(2);
            }

            return ETaskResult.StillRunning;
        }

        public override bool ShouldInterruptOnDamage() => true;
    }
}
