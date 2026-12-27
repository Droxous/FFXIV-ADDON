// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Net.Http.Json;
using System.Text;

namespace Questionable.External;

// Sends alerts to an address of the player's own: a Discord webhook, or anything that takes text, such as ntfy.
[RegisterSingleton]
internal sealed class PhoneAlert : IDisposable
{
    private static readonly TimeSpan SameTextWait = TimeSpan.FromMinutes(30);
    private static readonly TimeSpan AnyWait = TimeSpan.FromSeconds(20);

    private readonly Configuration _configuration;
    private readonly ILogger<PhoneAlert> _logger;
    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private string? _lastText;
    private DateTimeOffset _lastAt = DateTimeOffset.MinValue;

    public PhoneAlert(Configuration configuration, ILogger<PhoneAlert> logger)
        : this(configuration, logger, new HttpClient { Timeout = TimeSpan.FromSeconds(15) })
    {
    }

    internal PhoneAlert(Configuration configuration, ILogger<PhoneAlert> logger, HttpClient http, TimeProvider? clock = null)
    {
        _configuration = configuration;
        _logger = logger;
        _http = http;
        _clock = clock ?? TimeProvider.System;
    }

    // What the session got done, added to the message.
    internal Func<string?>? Summary { get; set; }

    internal string? LastProblem { get; private set; }

    public Task Send(string text, bool test = false)
    {
        if (!TryGetAddress(_configuration.Notifications.PhoneAddress, out Uri? address))
            return Task.CompletedTask;

        // A step that waits for the player asks again and again.
        DateTimeOffset now = _clock.GetUtcNow();
        if (!test && now - _lastAt < (text == _lastText ? SameTextWait : AnyWait))
            return Task.CompletedTask;

        (_lastText, _lastAt) = (text, now);
        string full = Summary?.Invoke() is { } summary ? $"{text}\n{summary}" : text;
        return Post(address, $"{Brand.Name}: {full}");
    }

    internal static bool TryGetAddress(string text, [NotNullWhen(true)] out Uri? address) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out address) && address.Scheme == Uri.UriSchemeHttps;

    internal static bool IsDiscord(Uri address) =>
        (address.Host is "discord.com" or "discordapp.com" || address.Host.EndsWith(".discord.com", StringComparison.Ordinal)) &&
        address.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal);

    private async Task Post(Uri address, string text)
    {
        try
        {
            using HttpContent content = IsDiscord(address)
                ? JsonContent.Create(new { content = text, allowed_mentions = new { parse = Array.Empty<string>() } })
                : new StringContent(text, Encoding.UTF8, "text/plain");
            using HttpResponseMessage response = await _http.PostAsync(address, content).ConfigureAwait(false);
            LastProblem = response.IsSuccessStatusCode ? null : _LF("The address answered with error {0}", (int)response.StatusCode);
            // The address works like a password, so it never goes into the log.
            if (!response.IsSuccessStatusCode)
                _logger.LogWarning("Phone alert was refused: {Status}", (int)response.StatusCode);
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            LastProblem = _L("Couldn't reach the address");
            _logger.LogWarning("Could not send a phone alert: {Problem}", e.GetType().Name);
        }
    }

    public void Dispose() => _http.Dispose();
}
