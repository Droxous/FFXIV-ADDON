// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using Questionable.Controller.Planning;

namespace Questionable.Controller.Steps.Activities;

// One ocean fishing trip, from the way to the dock until the boat is back.
internal static class OceanStep
{
    // Boat: when boarding starts, in UTC.
    internal sealed record Task(DateTime Boat) : ITask
    {
        public override string ToString() => $"OceanFishing({Boat:HH:mm} UTC)";
    }

    internal sealed class Executor(FeeshIpc feesh, NavigationSwap navigation, IClientState clientState, ICondition condition, ILogger<Executor> logger)
        : TaskExecutor<Task>, ITaskExecutor.IStoppable, ITaskExecutor.IDebugStateProvider
    {
        internal enum EPhase
        {
            Asking,
            Waiting,
            AtSea,
            Back,
        }

        private static readonly TimeSpan AskEvery = TimeSpan.FromSeconds(5);
        private static readonly TimeSpan AskLimit = TimeSpan.FromMinutes(2);
        // It may only sign up in the last minutes.
        private static readonly TimeSpan BoardingGrace = TimeSpan.FromMinutes(3);
        // Between its own steps it may look idle.
        private static readonly TimeSpan GaveUpAfter = TimeSpan.FromSeconds(15);
        // It cleans up the bags after a trip, when it's told to.
        private static readonly TimeSpan CleanUp = TimeSpan.FromMinutes(4);
        private static readonly TimeSpan BackFor = TimeSpan.FromSeconds(15);

        private EPhase _phase;
        private DateTime _since;
        private DateTime _nextAsk;
        private DateTime? _idleSince;
        private bool _fished;

        protected override bool Start()
        {
            _phase = EPhase.Asking;
            _since = DateTime.UtcNow;
            _nextAsk = DateTime.MinValue;
            _idleSince = null;
            _fished = false;
            return true;
        }

        public override ETaskResult Update()
        {
            DateTime now = DateTime.UtcNow;
            if (condition[ConditionFlag.BetweenAreas] || condition[ConditionFlag.BetweenAreas51])
                return ETaskResult.StillRunning;

            bool atSea = OceanBoat.IsAtSea(clientState.TerritoryType);
            _idleSince = feesh.GetBusy() == true ? null : _idleSince ?? now;
            switch (_phase)
            {
                case EPhase.Asking:
                    Ask(now);
                    break;

                case EPhase.Waiting when atSea:
                    logger.LogInformation("On the boat");
                    Go(EPhase.AtSea, now);
                    break;

                case EPhase.Waiting:
                    if (now > Task.Boat + OceanBoat.BoardingTime + BoardingGrace || now - _idleSince > GaveUpAfter)
                    {
                        StopNow();
                        if (navigation.LacksOriginal)
                            throw new NeedsPlayerException(NavigationSwap.LacksOriginalText);
                        throw new TaskException(_LE("Feesh didn't get on the boat. Check that Auto move is on in its settings."));
                    }

                    break;

                case EPhase.AtSea when atSea:
                    _fished |= condition[ConditionFlag.Fishing];
                    break;

                case EPhase.AtSea:
                    logger.LogInformation("Back from the boat (fished: {Fished})", _fished);
                    Go(EPhase.Back, now);
                    break;

                case EPhase.Back when now - _since > CleanUp || now - _since > BackFor && now - _idleSince > BackFor:
                    // It may be waiting for the next boat already.
                    StopNow();
                    if (!_fished)
                        throw new NeedsPlayerException(_LE("Feesh went on the boat but didn't fish. Turn on Cast and hook in its settings."));
                    return ETaskResult.TaskComplete;
            }

            return ETaskResult.StillRunning;
        }

        private void Ask(DateTime now)
        {
            // Switching the navigation has its own limit.
            if (!navigation.IsReadyToFish())
            {
                _since = now;
                return;
            }

            if (now < _nextAsk)
                return;

            _nextAsk = now + AskEvery;
            if (feesh.CatchTheBoat())
            {
                logger.LogInformation("Feesh goes to the {Boat} UTC boat", Task.Boat.ToString("HH:mm", CultureInfo.InvariantCulture));
                _idleSince = null;
                Go(EPhase.Waiting, now);
            }
            else if (now - _since > AskLimit)
                throw new TaskException(_LE("Feesh refused to go to the boat. Its window says why."));
        }

        private void Go(EPhase phase, DateTime now) => (_phase, _since) = (phase, now);

        public void StopNow()
        {
            if (_phase != EPhase.Asking && feesh.GetBusy() != false)
                feesh.StopTrip();
            _phase = EPhase.Asking;
        }

        public string GetDebugState() => _phase switch
        {
            EPhase.Asking => _L("Asking Feesh to catch the boat"),
            EPhase.Waiting => _LF("Feesh takes the boat at {0}", Task.Boat.ToLocalTime().ToString("t", CultureInfo.CurrentCulture)),
            EPhase.AtSea => _L("Feesh is fishing on the boat"),
            _ => _L("Back from the boat"),
        };

        public override bool ShouldInterruptOnDamage() => false;
    }
}
