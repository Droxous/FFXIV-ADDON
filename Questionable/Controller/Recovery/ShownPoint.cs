namespace Questionable.Controller.Recovery;

// Jump: the player jumped off here.
internal sealed record ShownPoint(float X, float Y, float Z, bool Jump = false)
{
    public Vector3 At => new(X, Y, Z);

    public static ShownPoint From(Vector3 position, bool jump = false) => new(position.X, position.Y, position.Z, jump);
}
