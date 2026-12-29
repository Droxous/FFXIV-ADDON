namespace Questionable.Controller.Recovery;

internal enum EStopCause
{
    Player,
    Finished,
    NothingLeft,
    Problem,
    // Trying the same thing again can't help.
    Hopeless,
}
