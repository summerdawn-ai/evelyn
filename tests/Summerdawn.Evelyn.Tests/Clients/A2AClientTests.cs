using System.Net;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Clients;

public sealed class A2AClientTests
{
    [Fact]
    public async Task AskAsync_UsesConfiguredRemoteEndpointAndApiKey()
    {
        var handler = new RecordingHandler();
        var configuration = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["Evelyn:Remote:Endpoint"] = "https://remote.example/api/a2a",
            ["Evelyn:Remote:Authentication:Mode"] = "ApiKey",
            ["Evelyn:Remote:Authentication:ApiKey"] = "remote-key",
        }).Build();
        var services = new ServiceCollection();
        services.Configure<A2AClientOptions>(configuration.GetSection("Evelyn:Remote"));
        using var provider = services.BuildServiceProvider();
        var client = new A2AClient(new HttpClient(handler), provider.GetRequiredService<IOptions<A2AClientOptions>>());

        var result = await client.AskAsync("Hello", conversationId: null, CancellationToken.None);

        Assert.Equal("Remote answer", result.Answer);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://remote.example/api/a2a/message:send", request.Url);
        Assert.Equal("remote-key", request.ApiKey);
    }

    [Fact]
    public async Task AskAsync_ExplicitPeerSettingsApplyOnlyToThatRequest()
    {
        var handler = new RecordingHandler();
        var options = Options.Create(new A2AClientOptions
        {
            Endpoint = "https://remote.example/api/a2a",
            Authentication = new AuthenticationOptions
            {
                Mode = AuthenticationMode.ApiKey,
                ApiKey = "remote-key",
            },
        });
        var client = new A2AClient(new HttpClient(handler), options);

        await client.AskAsync("https://peer.example/api/a2a/federation", "peer-key", "Hello peer", conversationId: null,
            CancellationToken.None);
        await client.AskAsync("Hello remote", conversationId: null, CancellationToken.None);

        Assert.Collection(
            handler.Requests,
            request =>
            {
                Assert.Equal("https://peer.example/api/a2a/federation/message:send", request.Url);
                Assert.Equal("peer-key", request.ApiKey);
            },
            request =>
            {
                Assert.Equal("https://remote.example/api/a2a/message:send", request.Url);
                Assert.Equal("remote-key", request.ApiKey);
            });
    }

    [Fact]
    public async Task AskAsync_WithNoAuthentication_DoesNotSendApiKey()
    {
        var handler = new RecordingHandler();
        var options = Options.Create(new A2AClientOptions
        {
            Endpoint = "https://remote.example/api/a2a",
        });
        var client = new A2AClient(new HttpClient(handler), options);

        await client.AskAsync("Hello", conversationId: null, CancellationToken.None);

        Assert.Null(Assert.Single(handler.Requests).ApiKey);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("invalid")]
    [InlineData("https://remote.example/api/a2a?query=value")]
    public async Task AskAsync_WithInvalidConfiguredEndpoint_FailsBeforeSendingRequest(string? endpoint)
    {
        var handler = new RecordingHandler();
        var client = new A2AClient(new HttpClient(handler), Options.Create(new A2AClientOptions { Endpoint = endpoint }));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => client.AskAsync("Hello", conversationId: null, CancellationToken.None));

        Assert.Contains("Evelyn:Remote:Endpoint must be configured", exception.Message);
        Assert.Empty(handler.Requests);
    }

    private sealed class RecordingHandler : HttpMessageHandler
    {
        public List<RecordedRequest> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(new RecordedRequest(
                request.RequestUri!.AbsoluteUri,
                request.Headers.TryGetValues("X-Api-Key", out var values) ? Assert.Single(values) : null));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"message":{"contextId":"conversation-1","parts":[{"kind":"text","text":"Remote answer"}]}}"""),
            });
        }
    }

    private sealed record RecordedRequest(string Url, string? ApiKey);
}
