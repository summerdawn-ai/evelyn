using Summerdawn.Evelyn.Database.Management;
using Summerdawn.Evelyn.Federation;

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

    private static FederationGrantProvider CreateProvider(ManagementDatabaseFixture fixture, string? federationGrantId) =>
        new(fixture.CreateDbContextFactory(), new StubFederationContext(federationGrantId), NullLogger<FederationGrantProvider>.Instance);

    [Fact]
    public async Task GetCurrentGrantAsync_WithAuthenticatedFederationGrant_ReturnsApprovedGrant()
    {
        await using var fixture = await ManagementDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, "federation-grant-1");

        var federationGrant = await provider.GetCurrentGrantAsync();

        Assert.NotNull(federationGrant);
        Assert.Equal("Charlie", federationGrant.Name);
        Assert.Equal("Charlie may read my contacts, but not my interactions.", federationGrant.PolicyText);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown-federation-grant")]
    public async Task GetCurrentGrantAsync_WithoutMatchingFederationGrant_ReturnsNull(string? federationGrantId)
    {
        await using var fixture = await ManagementDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, federationGrantId);

        Assert.Null(await provider.GetCurrentGrantAsync());
    }

    [Theory]
    [InlineData("charlie-key", true)]
    [InlineData("wrong-key", false)]
    public async Task GetGrantByApiKeyAsync_ResolvesOnlyKnownKeys(string apiKey, bool expectGrant)
    {
        await using var fixture = await ManagementDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, federationGrantId: null);

        var federationGrant = await provider.GetGrantByApiKeyAsync(apiKey);

        Assert.Equal(expectGrant, federationGrant is not null);
    }

    private sealed class StubFederationContext(string? federationGrantId) : IFederationContext
    {
        public string? FederationGrantId => federationGrantId;
    }
}
