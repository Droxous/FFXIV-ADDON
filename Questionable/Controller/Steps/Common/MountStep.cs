using Dalamud.Game.ClientState.Objects.SubKinds;
using FFXIVClientStructs.FFXIV.Client.Game.Character;
namespace Questionable.Controller.Steps.Common;

internal static class MountStep
{
    internal sealed record UnmountTask : ITask
    {
        public bool ShouldRedoOnInterrupt() => true;

        public override string ToString() => "Unmount";
    }

    internal sealed class UnmountExecutor
    (
        ICondition condition,
        ILogger<UnmountExecutor> logger,
        GameFunctions gameFunctions,
        IObjectTable objectTable)
        : TaskExecutor<UnmountTask>
    {
        private DateTime _continueAt = DateTime.MinValue;
        private bool _unmountTriggered;
        private int _tries;
        private const int MaxTries = 15;
        private int _landTries;
        private const int MaxLandTries = 20;

        protected override bool Start()
        {
            if (!condition[ConditionFlag.Mounted])
                return false;

            logger.LogInformation("Step explicitly wants no mount, trying to unmount...");
            if (condition[ConditionFlag.InFlight])
            {
                gameFunctions.Unmount();
                _continueAt = DateTime.Now.AddSeconds(1);
                return true;
            }

            _unmountTriggered = gameFunctions.Unmount();
            _continueAt = DateTime.Now.AddSeconds(1);
            return true;
        }

        public override ETaskResult Update()
        {
            // Already standing on the ground, so there is nothing left to wait for.
            if (_unmountTriggered && !condition[ConditionFlag.Mounted] && !condition[ConditionFlag.InFlight] && !condition[ConditionFlag.Jumping] && !IsUnmounting())
                return ETaskResult.TaskComplete;

            if (_continueAt >= DateTime.Now)
                return ETaskResult.StillRunning;

            if (IsUnmounting())
                return ETaskResult.StillRunning;

            if (!_unmountTriggered)
            {
                // Above a roof or steep rock the game never lands.
                if (++_landTries > MaxLandTries)
                    throw new TaskException(_LE("Couldn't get off the mount"));

                if (condition[ConditionFlag.InFlight])
                    gameFunctions.Unmount();
                else
                    _unmountTriggered = gameFunctions.Unmount();

                _continueAt = DateTime.Now.AddSeconds(1);
                return ETaskResult.StillRunning;
            }

            if (condition[ConditionFlag.Mounted] && condition[ConditionFlag.InCombat])
            {
                _unmountTriggered = gameFunctions.Unmount();
                _continueAt = DateTime.Now.AddSeconds(1);
                return ETaskResult.StillRunning;
            }

            if (!condition[ConditionFlag.Mounted])
                return ETaskResult.TaskComplete;

            // The first try can be lost, such as over ground the game won't land on.
            if (++_tries > MaxTries)
                throw new TaskException(_LE("Couldn't get off the mount"));
            _unmountTriggered = false;
            _continueAt = DateTime.Now.AddSeconds(2);
            return ETaskResult.StillRunning;
        }

        private unsafe bool IsUnmounting()
        {
            IPlayerCharacter? localPlayer = (IPlayerCharacter?)objectTable[0];
            if (localPlayer != null)
            {
                BattleChara* battleChara = (BattleChara*)localPlayer.Address;
                return (battleChara->Mount.Flags & 1) == 1;
            }

            return false;
        }

        public override bool ShouldInterruptOnDamage() => false;
    }
}
