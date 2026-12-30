using Questionable.Controller.Steps.Shared;

namespace Questionable.Controller.Recovery;

// Says when to rest before the next enemy. Once per fight, because health doesn't always come back.
internal sealed class RestWatch
{
    internal const float Low = 0.6f;

    private DateTime? _since;
    private bool _isOver;

    public bool IsResting => _since != null;

    public void Begin() => (_since, _isOver) = (null, false);

    // MayRest: nobody is fighting, and there is another enemy.
    public bool Needs(float health, bool mayRest, float low, DateTime now)
    {
        if (!mayRest)
        {
            Begin();
            return false;
        }

        if (_isOver)
            return false;

        if (Rest.IsNeeded(health, IsResting, now - (_since ?? now), low))
        {
            _since ??= now;
            return true;
        }

        (_isOver, _since) = (IsResting, null);
        return false;
    }
}
