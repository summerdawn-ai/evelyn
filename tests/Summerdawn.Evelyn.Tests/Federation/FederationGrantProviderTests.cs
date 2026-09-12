using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Federation;

public sealed class FederationGrantProviderTests
{
    private static FederationGrantEntity CreateGrant() => new()
    {
        Id = "federation-grant-1",
        Name = "Charlie",
        ApiKey = "charlie-key",
        PolicyText = "Charlie may read my contacts, but not my interactions.",
    };

    private static FederationGrantProvider CreateProvider(AppDatabaseFixture fixture, string? federationGrantId) =>
        new(fixture.CreateDbContextFactory(), new StubFederationContextAccessor(federationGrantId), NullLogger<FederationGrantProvider>.Instance);

    [Fact]
    public async Task GetCurrentGrantAsync_WithAuthenticatedFederationGrant_ReturnsApprovedGrant()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, "federation-grant-1");

        var federationGrant = await provider.GetCurrentGrantAsync();

        Assert.NotNull(federationGrant);
        Assert.Equal("Charlie", federationGrant.Name);
        Assert.Equal("Charlie may read my contacts, but not my interactions.", federationGrant.PolicyText);
    }

    [Fact]
    public async Task GetCurrentGrantAsync_WithoutAuthenticatedFederationContext_ReturnsNull()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, federationGrantId: null);

        Assert.Null(await provider.GetCurrentGrantAsync());
    }

    [Fact]
    public async Task GetCurrentGrantAsync_WithoutMatchingFederationGrant_ReturnsNull()
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, "unknown-federation-grant");

        Assert.Null(await provider.GetCurrentGrantAsync());
    }

    [Theory]
    [InlineData("charlie-key", true)]
    [InlineData("wrong-key", false)]
    public async Task GetGrantByApiKeyAsync_ResolvesOnlyKnownKeys(string apiKey, bool expectGrant)
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, federationGrantId: null);

        var federationGrant = await provider.GetGrantByApiKeyAsync(apiKey);

        Assert.Equal(expectGrant, federationGrant is not null);
    }

    private sealed class StubFederationContextAccessor(string? federationGrantId) : IFederationContextAccessor
    {
        public FederationContext? FederationContext => federationGrantId is null ? null : new FederationContext(federationGrantId);
    }
}
