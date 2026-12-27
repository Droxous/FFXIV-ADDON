using Questionable.Controller.Steps.Interactions;
using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller;

[RegisterSingleton]
internal sealed class StuckWatch(TimeProvider? timeProvider = null)
{
    internal const float MoveThreshold = 0.5f;
    internal const int MaxTries = 3;
    internal const int DelaySeconds = 30;
    // With all steps done, the quest moves on within a second or two.
    internal const int FinishedDelaySeconds = 10;
    private readonly TimeProvider _clock = timeProvider ?? TimeProvider.System;
    private (ElementId QuestId, byte Sequence, int Step)? _step;
    private ITask? _task;
    private Vector3 _position;
    private long _since;
    private (ElementId QuestId, byte Sequence)? _redone;
    private int _redos;

    public int Tries { get; private set; }

    public EResult Update((ElementId QuestId, byte Sequence, int Step) step, ITask? task, Vector3 position,
        bool paused, int maxTries, bool finished = false)
    {
        if (_step != step)
        {
            _step = step;
            // Doing the steps again passes through all of them, which must not start the count over.
            Tries = finished && _redone == (step.QuestId, step.Sequence) ? _redos : 0;
            Restart(task, position);
            return EResult.None;
        }

        if (paused || !ReferenceEquals(task, _task) || Vector3.Distance(position, _position) > MoveThreshold)
        {
            Restart(task, position);
            return EResult.None;
        }

        if (_clock.GetElapsedTime(_since) < TimeSpan.FromSeconds(DelayFor(finished, Tries)))
            return EResult.None;

        Restart(task, position);
        if (++Tries > maxTries)
        {
            _redone = null;
            return EResult.Stop;
        }

        if (finished)
            (_redone, _redos) = ((step.QuestId, step.Sequence), Tries);
        return EResult.Retry;
    }

    internal static int DelayFor(bool finished, int tries) => finished && tries == 0 ? FinishedDelaySeconds : DelaySeconds;

    public void Forget()
    {
        _redone = null;
        Reset();
    }

    public void Reset()
    {
        _step = null;
        _task = null;
        Tries = 0;
    }

    internal static bool CanRetry(EInteractionType? stepType, ITask? task) =>
        stepType is { } type && SafeSteps.Contains(type) && IsInteraction(task);

    // An interaction the game didn't count leaves no task to retry. Null: nothing can be done again safely.
    // The first time only what comes after the last fight or item, then the fights as well.
    internal static int? RedoFrom(QuestSequence? sequence, int tries)
    {
        if (sequence is not { Steps.Count: > 0 })
            return null;

        int tail = sequence.Steps.FindLastIndex(x => !SafeSteps.Contains(x.InteractionType)) + 1;
        if (tail == sequence.Steps.Count)
            return null;

        return tries > 1 && sequence.Steps.All(x => x.InteractionType == EInteractionType.Combat || SafeSteps.Contains(x.InteractionType)) ? 0 : tail;
    }

    private static readonly HashSet<EInteractionType> SafeSteps =
    [
        EInteractionType.Interact, EInteractionType.WalkTo, EInteractionType.AcceptQuest,
        EInteractionType.CompleteQuest, EInteractionType.UnlockTaxiStand, EInteractionType.AttuneAetheryte,
        EInteractionType.AttuneAethernetShard, EInteractionType.AttuneAetherCurrent,
        EInteractionType.RegisterFreeOrFavoredAetheryte, EInteractionType.Say, EInteractionType.Emote,
    ];

    private static bool IsInteraction(ITask? task) =>
        task is Interact.Task or Aetheryte.Attune or AethernetShard.Attune or AetherCurrent.Attune
            or AetheryteFreeOrFavored.Register or Say.Task or Emote.UseOnObject or Emote.UseOnSelf
            or WaitCondition.Task or WaitAtEnd.TerritoryEntered or WaitAtEnd.CompletionFlags
            or WaitAtEnd.QuestAccepted or WaitAtEnd.QuestCompleted;

    private void Restart(ITask? task, Vector3 position)
    {
        _task = task;
        _position = position;
        _since = _clock.GetTimestamp();
    }

    internal enum EResult
    {
        None,
        Retry,
        Stop,
    }
}
