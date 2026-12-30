using System.Text.Json;

namespace Questionable.External;

// The plugins that belong to Tireless with their newest versions, from the list they are installed from.
[RegisterSingleton]
internal sealed class OwnPluginList(ILogger<OwnPluginList> logger, HttpClient http) : IDisposable
{
    internal sealed record Entry(string InternalName, string Name, Version? Newest);

    // Until the list has been read, and when it can't be.
    private static readonly IReadOnlyList<Entry> Known =
    [
        new(Brand.Name, Brand.Name, null),
        new(Brand.NavigationPlugin, Brand.Navigation, null),
        new(Brand.DutyPlugin, Brand.Duty, null),
        new(Brand.BossPlugin, Brand.Boss, null),
        new(Brand.ShopPlugin, Brand.Shop, null),
        new(Brand.CombatPlugin, Brand.Combat, null),
        new(JunkAwayAccess.PluginName, JunkAwayAccess.PluginName, null),
    ];

    private static readonly TimeSpan ReadEvery = TimeSpan.FromHours(3);
    private static readonly TimeSpan RetryEvery = TimeSpan.FromMinutes(5);

    private readonly CancellationTokenSource _disposed = new();
    private volatile IReadOnlyList<Entry> _entries = Known;
    private DateTime _nextRead;

    public OwnPluginList(ILogger<OwnPluginList> logger)
        : this(logger, new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
    {
    }

    public IReadOnlyList<Entry> Entries => _entries;

    public bool IsRead => !ReferenceEquals(_entries, Known);

    // Only once someone looks, and not on every look.
    public void Refresh(bool now = false)
    {
        if (!now && DateTime.Now < _nextRead)
            return;

        _nextRead = DateTime.Now + RetryEvery;
        _ = Read();
    }

    private async Task Read()
    {
        try
        {
            string json = await http.GetStringAsync(new Uri(Brand.PluginList), _disposed.Token).ConfigureAwait(false);
            if (Parse(json) is not { Count: > 0 } entries)
                return;

            _entries = entries;
            _nextRead = DateTime.Now + ReadEvery;
        }
        catch (Exception e) when (e is HttpRequestException or OperationCanceledException or JsonException)
        {
            logger.LogInformation("Couldn't read the list of plugins: {Message}", e.Message);
        }
    }

    internal static List<Entry> Parse(string json)
    {
        using JsonDocument list = JsonDocument.Parse(json);
        List<Entry> found = [];
        if (list.RootElement.ValueKind != JsonValueKind.Array)
            return found;

        foreach (JsonElement plugin in list.RootElement.EnumerateArray())
            if (TextOf(plugin, "InternalName") is { Length: > 0 } internalName)
                found.Add(new(internalName, TextOf(plugin, "Name") ?? internalName, Version.TryParse(TextOf(plugin, "AssemblyVersion"), out Version? version) ? version : null));
        return found;
    }

    private static string? TextOf(JsonElement plugin, string name) =>
        plugin.ValueKind == JsonValueKind.Object && plugin.TryGetProperty(name, out JsonElement value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    public void Dispose()
    {
        _disposed.Cancel();
        _disposed.Dispose();
        http.Dispose();
    }
}
