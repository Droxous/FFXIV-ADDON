// Authored with LLM assistance, changes must be reviewed and owned by a human.
// Initial version reviewed and owned by @Droxous
using System.Net;
using System.Net.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Questionable.External;
using Xunit;

namespace Questionable.Tests.Steps;

public sealed class PhoneAlertTests
{
    private sealed class Recorder : HttpMessageHandler
    {
        public List<(string? Type, string Body)> Sent { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Sent.Add((request.Content!.Headers.ContentType?.MediaType, await request.Content.ReadAsStringAsync(cancellationToken)));
            return new HttpResponseMessage(HttpStatusCode.OK);
        }
    }

    private static (PhoneAlert Alert, Recorder Sent) Create(string address)
    {
        Recorder recorder = new();
        Configuration configuration = new();
        configuration.Notifications.PhoneAddress = address;
        return (new PhoneAlert(configuration, NullLogger<PhoneAlert>.Instance, new HttpClient(recorder)), recorder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("http://example.com/topic")]
    [InlineData("not an address")]
    public async Task BadAddress_SendsNothing(string address)
    {
        (PhoneAlert alert, Recorder sent) = Create(address);

        await alert.Send("text");

        Assert.Empty(sent.Sent);
    }

    [Fact]
    public async Task SameText_IsSentOnce()
    {
        (PhoneAlert alert, Recorder sent) = Create("https://example.com/topic");

        await alert.Send("text");
        await alert.Send("text");

        Assert.Equal([("text/plain", "Tireless: text")], sent.Sent);
    }

    [Fact]
    public async Task EndOfRun_IsAlwaysSent()
    {
        (PhoneAlert alert, Recorder sent) = Create("https://example.com/topic");

        await alert.Send("text", always: true);
        await alert.Send("text", always: true);

        Assert.Equal(2, sent.Sent.Count);
    }

    [Fact]
    public async Task Discord_GetsJson()
    {
        (PhoneAlert alert, Recorder sent) = Create("https://discord.com/api/webhooks/1/abc");
        alert.Summary = () => "3 quests";

        await alert.Send("text");

        Assert.Equal("application/json", sent.Sent[0].Type);
        Assert.Contains("\"content\":\"Tireless: text\\n3 quests\"", sent.Sent[0].Body, StringComparison.Ordinal);
    }
}
