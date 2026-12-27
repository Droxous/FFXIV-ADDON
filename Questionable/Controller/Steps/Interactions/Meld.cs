// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using ECommons.UIHelpers.AddonMasterImplementations;
using FFXIVClientStructs.FFXIV.Client.Game;
using FFXIVClientStructs.FFXIV.Client.UI.Agent;
using FFXIVClientStructs.FFXIV.Component.GUI;
using Questionable.Controller.Steps.Movement;
using static FFXIVClientStructs.FFXIV.Client.UI.Agent.AgentMateriaAttach;
using Callback = ECommons.Automation.Callback;
using Quest = Questionable.Domain.Quest;

namespace Questionable.Controller.Steps.Interactions;

// Attaches one materia to the piece a quest wants. What the window answers to follows Reliquary by Kage (BSD 3-Clause).
internal static class Meld
{
    internal sealed class Factory : ITaskFactory
    {
        public IEnumerable<ITask> CreateAllTasks(Quest quest, QuestSequence sequence, QuestStep step)
        {
            if (!MeldQuests.IsStep(quest.Id, step) || MeldQuests.Of(quest.Id) is not { } materia ||
                MeldQuests.GearFor(sequence, step) is not { ItemId: { } gear } craft)
                return [];

            return [new MountStep.UnmountTask(), new Task(gear, craft.ItemQuality, materia)];
        }
    }

    internal sealed record Task(uint Gear, EItemQuality Quality, uint Materia) : ITask
    {
        public override string ToString() => $"Meld({Gear}, {Materia})";
    }

    // Which tab of the window has the piece.
    internal static FilterCategory TabOf(InventoryType place) => place switch
    {
        InventoryType.ArmoryMainHand or InventoryType.ArmoryOffHand => FilterCategory.ArmouryWeapon,
        InventoryType.ArmoryHead or InventoryType.ArmoryBody or InventoryType.ArmoryHands => FilterCategory.ArmouryHeadBodyHands,
        InventoryType.ArmoryLegs or InventoryType.ArmoryFeets => FilterCategory.ArmouryLegsFeet,
        InventoryType.ArmoryNeck or InventoryType.ArmoryEar => FilterCategory.ArmouryNeckEars,
        InventoryType.ArmoryWrist or InventoryType.ArmoryRings => FilterCategory.ArmouryWristRing,
        _ => FilterCategory.Inventory,
    };

    internal sealed unsafe class Executor(
        MateriaBag bag,
        GameFunctions gameFunctions,
        QuestFunctions questFunctions,
        MovementController movement,
        ICondition condition,
        IDataManager dataManager,
        ILogger<Executor> logger) : TaskExecutor<Task>, ITaskExecutor.IStoppable
    {
        // Materia Melding, and the one that replaces it after Melding Materia Muchly.
        private const uint Melding = 12;
        private const uint AdvancedMelding = 13;
        private static readonly QuestId AdvancedUnlock = new(640);
        // In a free slot it always works.
        private const int Certain = 100;
        private static readonly TimeSpan Limit = TimeSpan.FromSeconds(60);
        private static readonly TimeSpan CloseLimit = TimeSpan.FromSeconds(20);

        private DateTime _giveUpAt;
        private DateTime _nextTry;
        private uint _materia;
        private bool _done;

        private static AgentMateriaAttach* Agent => Instance();

        protected override bool Start()
        {
            _done = false;
            if (bag.HasMelded(Task.Gear, Task.Quality, Task.Materia))
                return false;

            string gear = dataManager.ItemName(Task.Gear);
            if (!questFunctions.IsQuestComplete(MeldQuests.Unlock))
                throw new NeedsPlayerException(_LE("{0} needs materia in it, and you can't attach any yet. Do the quest \"Waking the Spirit\" first, then restart Questionable.", gear));
            if (bag.FindEmpty(Task.Gear, Task.Quality) == null)
                throw new TaskException(_LE("There is no {0} without materia in your bags.", gear));
            if (bag.Pick(Task.Gear, Task.Materia) is not { } materia)
                throw new NeedsPlayerException(Task.Materia == MeldQuests.AnyMateria
                    ? _LE("{0} needs a materia in it, and none in your bags fits. Get one of the lowest grade, for example from the market board, then restart Questionable.", gear)
                    : _LE("{0} needs a {1} in it, and you have none. Get one, for example from the market board, then restart Questionable.", gear, dataManager.ItemName(Task.Materia)));

            _materia = materia;
            _giveUpAt = DateTime.Now + Limit;
            _nextTry = DateTime.MinValue;
            movement.Stop();
            logger.LogInformation("Attaching materia {Materia} to {Gear}", _materia, Task.Gear);
            return true;
        }

        public override ETaskResult Update()
        {
            if (DateTime.Now < _nextTry)
                return ETaskResult.StillRunning;

            _nextTry = DateTime.Now.AddSeconds(1);
            if (!_done && bag.HasMelded(Task.Gear, Task.Quality, Task.Materia))
            {
                _done = true;
                _giveUpAt = DateTime.Now + CloseLimit;
            }

            if (_done)
            {
                // The character is free a moment after the window is gone.
                if (Window() == null && !condition[ConditionFlag.MeldingMateria] || DateTime.Now > _giveUpAt)
                    return ETaskResult.TaskComplete;
                Close();
                return ETaskResult.StillRunning;
            }

            if (DateTime.Now > _giveUpAt)
            {
                Close();
                throw new TaskException(_LE("The materia couldn't be attached to {0}.", dataManager.ItemName(Task.Gear)));
            }

            Next();
            return ETaskResult.StillRunning;
        }

        // One click at a time: open the window, its tab, the piece, the materia, then confirm.
        private void Next()
        {
            InventoryItem* gear = bag.FindEmpty(Task.Gear, Task.Quality);
            if (gear == null)
                return;

            AtkUnitBase* window = Window();
            if (window == null)
                Open();
            else if (GenericHelpers.TryGetAddonMaster<AddonMaster.MateriaAttachDialog>(out var dialog) && dialog.IsAddonReady)
                Confirm(dialog, gear);
            else if (Agent == null || Agent->Data == null || Agent->UpdateState != 0)
                return;
            else if (Agent->Category != TabOf(gear->Container))
                Callback.Fire(window, true, 0, (int)TabOf(gear->Container));
            else if (Row(Agent->Data->ItemArraySorted, Agent->SelectedItemIndex, Agent->ItemCount) != gear)
                Click(window, 1, Agent->Data->ItemArraySorted, Agent->ItemCount, x => (InventoryItem*)x == gear);
            else
                Click(window, 2, Agent->Data->MateriaArraySorted, Agent->MateriaCount, x => ((InventoryItem*)x)->ItemId == _materia);
        }

        private void Open()
        {
            if (condition[ConditionFlag.Mounted])
                gameFunctions.Unmount();
            else if (!gameFunctions.IsOccupied() && !condition[ConditionFlag.InCombat])
            {
                ActionManager.Instance()->UseAction(ActionType.GeneralAction, questFunctions.IsQuestComplete(AdvancedUnlock) ? AdvancedMelding : Melding);
                _nextTry = DateTime.Now.AddSeconds(2);
            }
        }

        private void Confirm(AddonMaster.MateriaAttachDialog dialog, InventoryItem* gear)
        {
            // The game only takes it once the character has begun.
            if (!condition[ConditionFlag.MeldingMateria] || Agent == null || Agent->Data == null)
                return;

            InventoryItem* materia = Row(Agent->Data->MateriaArraySorted, Agent->SelectedMateriaIndex, Agent->MateriaCount);
            if (Row(Agent->Data->ItemArraySorted, Agent->SelectedItemIndex, Agent->ItemCount) != gear ||
                materia == null || materia->ItemId != _materia || dialog.SuccessRate < Certain)
            {
                logger.LogWarning("Not confirming: another piece or materia is picked, or the chance is only {Rate}%", dialog.SuccessRate);
                dialog.Return();
                return;
            }

            dialog.Meld();
            _nextTry = DateTime.Now.AddSeconds(3);
        }

        private static InventoryItem* Row(MateriaAttachEntry** rows, int row, int count) =>
            rows != null && row >= 0 && row < count && rows[row] != null ? rows[row]->Item : null;

        private static void Click(AtkUnitBase* window, int list, MateriaAttachEntry** rows, int count, Func<nint, bool> isWanted)
        {
            for (int row = 0; row < count; row++)
            {
                InventoryItem* item = Row(rows, row, count);
                if (item == null || !isWanted((nint)item))
                    continue;

                Callback.Fire(window, true, list, row, 1, 0);
                return;
            }
        }

        private static AtkUnitBase* Window() =>
            GenericHelpers.TryGetAddonByName("MateriaAttach", out AtkUnitBase* window) && window->IsVisible && window->IsReady ? window : null;

        private static void Close()
        {
            AtkUnitBase* window = Window();
            if (window != null)
                Callback.Fire(window, true, -1);
        }

        public void StopNow() => Close();

        public override bool ShouldInterruptOnDamage() => true;
    }
}
