// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
namespace Questionable.Controller.Recovery;

// Ways out of the area of a fight, one after another until the player is far enough away.
internal sealed class StepOut(Vector3 center)
{
    internal const float Enough = 45;
    private const float Radius = 60;

    // Opposite sides first: a wall or a cliff is seldom on both.
    private static readonly int[] Eighths = [0, 4, 2, 6, 1, 5, 3, 7];

    private int _next;

    public Vector3? Next(Vector3 position)
    {
        if (_next >= Eighths.Length || Vector2.Distance(new(position.X, position.Z), new(center.X, center.Z)) >= Enough)
            return null;

        (float sin, float cos) = MathF.SinCos(Eighths[_next++] * MathF.Tau / 8);
        return center + new Vector3(cos * Radius, 0, sin * Radius);
    }
}
