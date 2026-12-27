// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Tells whether nobody is at the controls, while no run is on.
internal sealed class AwayWatch
{
    // Without mouse, keyboard or controller.
    internal static readonly TimeSpan Untouched = TimeSpan.FromSeconds(20);
    // Other plugins also set back the game's timer, so standing still for long counts as well.
    internal static readonly TimeSpan LongStill = TimeSpan.FromMinutes(2);
    internal static readonly TimeSpan Still = TimeSpan.FromSeconds(5);
    // Walking up to an enemy sets back the game's timer too.
    internal static readonly TimeSpan AfterFight = TimeSpan.FromMinutes(1);
    // AntiAfkKick taps a key once every 30 seconds or more. Somebody who comes back does more than that.
    private static readonly TimeSpan TapEvery = TimeSpan.FromSeconds(20);
    private static readonly TimeSpan TapLength = TimeSpan.FromSeconds(1.5);
    private const float Moved = 1;

    private DateTime? _at;
    private DateTime _stillSince;
    private DateTime _awayUntil;
    private DateTime _tappedAt;
    private Vector3 _position;
    private float _reading;
    private TimeSpan _untouched;

    // Input: the game's seconds since the last input. Acting: the player fights or casts.
    public bool Update(float input, Vector3 position, bool acting, DateTime now)
    {
        TimeSpan passed = _at is { } at ? now - at : TimeSpan.Zero;
        bool touched = input < _reading + passed.TotalSeconds - 0.5;
        if (touched && _at != null && _untouched >= Untouched && now - _tappedAt >= TapEvery)
            _tappedAt = now;
        // Pressing and letting go can be seen one after the other.
        touched &= now - _tappedAt > TapLength;
        _untouched = _at == null || touched ? TimeSpan.FromSeconds(Math.Max(0, input)) : _untouched + passed;
        if (_at == null || acting || Vector3.Distance(position, _position) > Moved)
            (_position, _stillSince) = (position, now);
        (_at, _reading) = (now, input);

        TimeSpan still = now - _stillSince;
        return still >= Still && (_untouched >= Untouched || still >= LongStill || now < _awayUntil);
    }

    // This plugin just set the game's timer to 0.
    public void SetBack() => _reading = 0;

    public void Fought(DateTime now) => _awayUntil = now + AfterFight;

    public void Returned()
    {
        _at = null;
        _reading = 0;
        _awayUntil = default;
        _tappedAt = default;
    }
}
