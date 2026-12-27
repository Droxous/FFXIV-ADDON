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
    private static readonly TimeSpan AnyWait = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan[] RetryWaits = [TimeSpan.FromSeconds(10), TimeSpan.FromMinutes(1), TimeSpan.FromMinutes(5)];
    private const int MaxWaiting = 10;

    private readonly Configuration _configuration;
    private readonly ILogger<PhoneAlert> _logger;
    private readonly HttpClient _http;
    private readonly TimeProvider _clock;
    private readonly Dictionary<string, DateTimeOffset> _sentAt = [];
    private readonly Queue<(Uri Address, string Text, string Full)> _waiting = [];
    private readonly CancellationTokenSource _disposed = new();
    private bool _sending;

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

    // Always: also when the same text was sent a moment ago.
    public Task Send(string text, bool always = false)
    {
        if (!TryGetAddress(_configuration.Notifications.PhoneAddress, out Uri? address))
            return Task.CompletedTask;

        string full = Summary?.Invoke() is { } summary ? $"{text}\n{summary}" : text;
        lock (_waiting)
        {
            // A step that waits for the player asks again and again.
            DateTimeOffset now = _clock.GetUtcNow();
            if (!always && _sentAt.TryGetValue(text, out DateTimeOffset at) && now - at < SameTextWait || _waiting.Count >= MaxWaiting)
                return Task.CompletedTask;

            _sentAt[text] = now;
            _waiting.Enqueue((address, text, $"{Brand.Name}: {full}"));
            if (_sending)
                return Task.CompletedTask;
            _sending = true;
        }

        return SendWaiting();
    }

    // One after the other with a pause, because Discord refuses messages that come too fast.
    private async Task SendWaiting()
    {
        while (true)
        {
            (Uri Address, string Text, string Full) next;
            lock (_waiting)
            {
                if (!_waiting.TryDequeue(out next))
                {
                    _sending = false;
                    return;
                }
            }

            bool sent = await Post(next.Address, next.Full).ConfigureAwait(false);
            foreach (TimeSpan wait in RetryWaits)
            {
                if (sent)
                    break;
                await Wait(wait).ConfigureAwait(false);
                sent = await Post(next.Address, next.Full).ConfigureAwait(false);
            }

            bool more;
            lock (_waiting)
            {
                if (!sent)
                    _sentAt.Remove(next.Text);
                more = _waiting.Count > 0;
            }

            if (more)
                await Wait(AnyWait).ConfigureAwait(false);
        }
    }

    private Task Wait(TimeSpan time) => Task.Delay(time, _clock, _disposed.Token);

    internal static bool TryGetAddress(string text, [NotNullWhen(true)] out Uri? address) =>
        Uri.TryCreate(text.Trim(), UriKind.Absolute, out address) && address.Scheme == Uri.UriSchemeHttps;

    internal static bool IsDiscord(Uri address) =>
        (address.Host is "discord.com" or "discordapp.com" || address.Host.EndsWith(".discord.com", StringComparison.Ordinal)) &&
        address.AbsolutePath.StartsWith("/api/webhooks/", StringComparison.Ordinal);

    private async Task<bool> Post(Uri address, string text)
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
            // A wrong address stays wrong.
            return response.IsSuccessStatusCode || (int)response.StatusCode is >= 400 and < 500 and not 429;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            LastProblem = _L("Couldn't reach the address");
            _logger.LogWarning("Could not send a phone alert: {Problem}", e.GetType().Name);
            return false;
        }
    }

    public void Dispose()
    {
        _disposed.Cancel();
        _http.Dispose();
        _disposed.Dispose();
    }
}
