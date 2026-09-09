using System.Net;

using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.Tests.Federation;

public sealed class FederationServicePeerNameTests
{
    [Fact]
    public async Task CreatePeerAsync_WithCaseInsensitiveDuplicateName_ThrowsClearConflict()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var handler = new StubHttpMessageHandler();
        var service = new FederationService(
            fixture.CreateDbContextFactory(),
            new StubHttpClientFactory(new HttpClient(handler)),
            NullLogger<FederationService>.Instance);
        await service.CreatePeerAsync(new CreateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation", "first-key"));

        var exception = await Assert.ThrowsAsync<FederationNameConflictException>(
            () => service.CreatePeerAsync(new CreateFederationPeerRequest("sam", "https://sam.example/api/a2a/federation", "second-key")));

        Assert.Contains("peer named 'sam' already exists", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubHttpClientFactory(HttpClient httpClient) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => httpClient;
    }

    private sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("""{"name":"This Evelyn","policyText":"Contacts only."}"""),
            });
    }
}
