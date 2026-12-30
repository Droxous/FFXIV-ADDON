namespace Questionable.External;

// Gather & Chill only walks while this plugin is on, whichever navigation answers.
[RegisterSingleton]
internal sealed class VnavmeshIpc : Ipc, IDisposable
{
    private readonly IDalamudPluginInterface _pluginInterface;
    private readonly EzIPCDisposalToken[] _disposalTokens;

    [EzIPC("Nav.IsReady")] private readonly Func<bool> _isReady = null!;
    [EzIPC("Nav.BuildProgress")] private readonly Func<float> _buildProgress = null!;
    [EzIPC("Path.IsRunning")] private readonly Func<bool> _isRunning = null!;

    public VnavmeshIpc(IDalamudPluginInterface pluginInterface)
    {
        _pluginInterface = pluginInterface;
        _disposalTokens = EzIPC.Init(this, InternalName, SafeWrapper.None);
    }

    public override string InternalName => "vnavmesh";
    public bool IsInstalled => _pluginInterface.InstalledPlugins.Any(x => x.InternalName == InternalName);
    public bool IsWalking => IsLoaded() && IpcInvoke.SafeFunc(() => _isRunning(), fallback: false);

    public override bool IsReady() => IsLoaded() && IpcInvoke.SafeFunc(() => _isReady(), fallback: false);

    // Null: it isn't making a map.
    public float? MapProgress => IsLoaded() && !IsReady() && IpcInvoke.SafeFunc(() => _buildProgress(), fallback: -1) is >= 0 and var progress
        ? progress
        : null;

    public void Dispose() => DisposeAll(_disposalTokens);
}
