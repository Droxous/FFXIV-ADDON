namespace Questionable.Controller.Steps;

public sealed class NeedsPlayerException : TaskException
{
    public NeedsPlayerException()
    {
    }

    public NeedsPlayerException(string message)
        : base(message)
    {
    }

    public NeedsPlayerException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    internal NeedsPlayerException(LocalText text, Exception? innerException = null)
        : base(text, innerException)
    {
    }

    // The player stopped it on purpose, so nothing may start it again.
    internal bool ByPlayer { get; init; }

    internal static NeedsPlayerException PluginMissing(string plugin, LocalText purpose, Exception? innerException = null) =>
        new(PluginMissingText(plugin, purpose), innerException);

    internal static LocalText PluginMissingText(string plugin, LocalText purpose) =>
        _LE("Questionable needs {0} for {1}, and it isn't answering. Install, enable or update it from the Plugins page in Questionable's settings, then restart Questionable.",
            plugin, purpose);
}
