using System.Net;
using System.Net.Http.Headers;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Tests.Federation;

public sealed class FederationServiceTests
{
    [Fact]
    public async Task CreateGrantAsync_WithCaseInsensitiveDuplicateName_ThrowsClearConflict()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var service = CreateService(fixture);
        await service.CreateGrantAsync(new CreateFederationGrantRequest("Charlie", "Contacts only."));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreateGrantAsync(new CreateFederationGrantRequest("charlie", "Interactions only.")));

        Assert.Contains("grant named 'charlie' already exists", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task GetPeerByNameAsync_WithDifferentCase_ReturnsPeer()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var service = CreateService(
            fixture,
            new StubHttpMessageHandler(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts only."}"""),
                },
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts only."}"""),
                }));
        var created = await service.CreatePeerAsync(
            new CreateFederationPeerRequest("Nathan", "https://nathan.example/api/a2a/federation", "peer-key"));

        var peer = await service.GetPeerByNameAsync("nAtHaN");

        Assert.NotNull(peer);
        Assert.Equal(created.Id, peer.Id);
        Assert.Equal("Nathan", peer.Name);
    }

    [Fact]
    public async Task CreatePeerAsync_WithCaseInsensitiveDuplicateName_ThrowsClearConflict()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var service = CreateService(
            fixture,
            new StubHttpMessageHandler(
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts only."}"""),
                },
                new HttpResponseMessage(HttpStatusCode.OK)
                {
                    Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts only."}"""),
                }));
        await service.CreatePeerAsync(new CreateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation", "first-key"));

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(
            () => service.CreatePeerAsync(new CreateFederationPeerRequest("sam", "https://sam.example/api/a2a/federation", "second-key")));

        Assert.Contains("peer named 'sam' already exists", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePeerAsync_ValidatesPolicy()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var handler = new StubHttpMessageHandler(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts approved by the owner."}"""),
            });
        var service = CreateService(fixture, handler);

        var peer = await service.CreatePeerAsync(new CreateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation/", "sam-secret"));
        var listed = await service.ListPeersAsync();

        Assert.Equal("Contacts approved by the owner.", peer.PolicyText);
        Assert.Equal(new Uri("https://sam.example/api/a2a/federation/policy"), handler.RequestUri);
        Assert.Equal("sam-secret", handler.ApiKey);
        Assert.Single(listed);
    }

    [Fact]
    public async Task UpdatePeerAsync_ValidatesNewPolicyBeforePersistingIt()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var handler = new StubHttpMessageHandler(
            new HttpResponseMessage(HttpStatusCode.OK) { Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts only."}""") },
            new HttpResponseMessage(HttpStatusCode.OK) { Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts and interactions."}""") });
        var service = CreateService(fixture, handler);
        var created = await service.CreatePeerAsync(new CreateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation", "old-key"));

        var updated = await service.UpdatePeerAsync(created.Id, new UpdateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation", "new-key"));

        Assert.NotNull(updated);
        Assert.Equal("Contacts and interactions.", updated.PolicyText);
        Assert.Equal(2, handler.RequestCount);
        Assert.Equal("new-key", handler.ApiKey);
    }

    [Fact]
    public async Task CreatePeerAsync_WhenValidationIsSkipped_SavesWithoutPolicy()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var handler = new StubHttpMessageHandler();
        var service = CreateService(fixture, handler);

        var peer = await service.CreatePeerAsync(
            new CreateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation", "sam-secret", SkipValidation: true));

        Assert.Null(peer.PolicyText);
        Assert.Equal(0, handler.RequestCount);
    }

    [Fact]
    public async Task UpdatePeerAsync_WhenValidationIsSkipped_ClearsExistingPolicy()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var handler = new StubHttpMessageHandler(
            new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = CreateJsonContent("""{"name":"This Evelyn","policyText":"Contacts only."}"""),
            });
        var service = CreateService(fixture, handler);
        var created = await service.CreatePeerAsync(
            new CreateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation", "old-key"));

        var updated = await service.UpdatePeerAsync(
            created.Id,
            new UpdateFederationPeerRequest("Sam", "https://sam.example/api/a2a/federation", "new-key", SkipValidation: true));

        Assert.NotNull(updated);
        Assert.Null(updated.PolicyText);
        Assert.Equal(1, handler.RequestCount);
    }

    private static FederationService CreateService(AppDatabaseFixture fixture, HttpMessageHandler? handler = null) =>
        new(fixture.CreateDbContextFactory(),
            new A2AClient(new HttpClient(handler ?? new StubHttpMessageHandler()), Options.Create(new RemoteOptions())),
            NullLogger<FederationService>.Instance);

    private static StringContent CreateJsonContent(string content) =>
        new(content, MediaTypeHeaderValue.Parse("application/json"));

    private sealed class StubHttpMessageHandler(params HttpResponseMessage[] responses) : HttpMessageHandler
    {
        private readonly Queue<HttpResponseMessage> responses = new(responses);

        public Uri? RequestUri { get; private set; }

        public string? ApiKey { get; private set; }

        public int RequestCount { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            RequestUri = request.RequestUri;
            ApiKey = request.Headers.GetValues("X-Api-Key").SingleOrDefault();
            RequestCount++;
            return Task.FromResult(responses.Count > 0 ? responses.Dequeue() : new HttpResponseMessage(HttpStatusCode.InternalServerError));
        }
    }
}
