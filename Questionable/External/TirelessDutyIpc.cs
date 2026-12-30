namespace Questionable.External;

// What Tireless Duty answers under its own name, on top of AutoDuty's calls.
[RegisterSingleton]
internal sealed class TirelessDutyIpc : Ipc, IDisposable
{
    // Its numbers for the ways into a duty.
    internal const int Support = 0, Players = 1, Unrestricted = 2, Lesson = 6;

    [EzIPC] public Func<uint, int, string> GetProblem { get; private set; } = null!;
    [EzIPC] public Func<uint, int, int, string> Run { get; private set; } = null!;
    [EzIPC] public Func<string> GetStatus { get; private set; } = null!;

    private readonly ILogger<TirelessDutyIpc> _logger;
    private readonly EzIPCDisposalToken[] _disposalTokens;

    public TirelessDutyIpc(ILogger<TirelessDutyIpc> logger)
    {
        _logger = logger;
        _disposalTokens = EzIPC.Init(this, InternalName, SafeWrapper.None);
    }

    public override string InternalName => Brand.DutyPlugin;
    // While AutoDuty is installed, that one runs the duties.
    public override bool IsLoaded() => AutoDutyIpc.UsesTirelessDuty;
    public override bool IsReady() => IsLoaded() && Status != null;

    // What it does now, or why it stopped.
    public string? Status => IpcInvoke.SafeFunc<string?>(() => GetStatus(), fallback: null, _logger, "Unable to read Tireless Duty's status");

    // Why it can't start the duty now. Null when it can, or when it doesn't say.
    public string? FindProblem(uint cfcId, int way) =>
        IpcInvoke.SafeFunc(() => GetProblem(cfcId, way), fallback: "", _logger, "Unable to ask Tireless Duty about duty {Duty}", cfcId) is { Length: > 0 } problem
            ? problem
            : null;

    public void Dispose() => DisposeAll(_disposalTokens);
}
