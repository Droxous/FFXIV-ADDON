namespace Questionable.Controller.Planning;

internal enum ETestResult
{
    Worked,
    Failed,
    // It couldn't even start, such as without the plugin or the level for it.
    NotNow,
}
