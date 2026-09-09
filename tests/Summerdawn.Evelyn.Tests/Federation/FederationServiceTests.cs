using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;

using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.Tests.Federation;

public sealed class FederationServiceTests
{
    [Fact]
    public async Task CreateGrantAsync_GeneratesKeyAndListsOnlySafeSummary()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var service = CreateService(fixture);

        var created = await service.CreateGrantAsync(new CreateFederationGrantRequest("Charlie", "Contacts only."));
        var listed = await service.ListGrantsAsync();

        Assert.NotEmpty(created.ApiKey);
        Assert.Single(listed);
        Assert.Equal("Charlie", listed[0].Name);
        Assert.DoesNotContain(created.ApiKey, JsonSerializer.Serialize(listed), StringComparison.Ordinal);
    }

    [Fact]
    public async Task CreateGrantAsync_WithCaseInsensitiveDuplicateName_ThrowsClearConflict()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        var service = CreateService(fixture);
        await service.CreateGrantAsync(new CreateFederationGrantRequest("Charlie", "Contacts only."));

        var exception = await Assert.ThrowsAsync<FederationNameConflictException>(
            () => service.CreateGrantAsync(new CreateFederationGrantRequest("charlie", "Interactions only.")));

        Assert.Contains("grant named 'charlie' already exists", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task CreatePeerAsync_ValidatesPolicyAndListsWithoutApiKey()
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
        Assert.DoesNotContain("sam-secret", JsonSerializer.Serialize(listed), StringComparison.Ordinal);

        var details = await service.GetPeerAsync(peer.Id);
        Assert.NotNull(details);
        Assert.Equal("sam-secret", details.ApiKey);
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
        new(fixture.CreateDbContextFactory(), new StubHttpClientFactory(new HttpClient(handler ?? new StubHttpMessageHandler())
        {
            BaseAddress = new Uri("https://localhost"),
        }), NullLogger<FederationService>.Instance);

    private static StringContent CreateJsonContent(string content) =>
        new(content, MediaTypeHeaderValue.Parse("application/json"));

    private sealed class StubHttpClientFactory(HttpClient httpClient) : IHttpClientFactory
    {
        public HttpClient CreateClient(string name) => httpClient;
    }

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
