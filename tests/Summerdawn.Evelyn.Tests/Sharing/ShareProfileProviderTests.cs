using Summerdawn.Evelyn.Database.Management;
using Summerdawn.Evelyn.Sharing;

namespace Summerdawn.Evelyn.Tests.Sharing;

public sealed class ShareProfileProviderTests
{
    private static ShareGrantEntity CreateGrant() => new()
    {
        Id = "share-1",
        Name = "Charlie",
        ApiKey = "charlie-key",
        PolicyText = "Charlie may read my contacts, but not my interactions.",
        AllowedTables = "Contact, ContactIdentity",
    };

    private static ShareProfileProvider CreateProvider(ManagementDatabaseFixture fixture, string? shareId) =>
        new(fixture.CreateDbContextFactory(), new StubShareContext(shareId), NullLogger<ShareProfileProvider>.Instance);

    [Fact]
    public async Task GetCurrentProfileAsync_WithAuthenticatedShare_ReturnsApprovedProfile()
    {
        await using var fixture = await ManagementDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, "share-1");

        var profile = await provider.GetCurrentProfileAsync();

        Assert.NotNull(profile);
        Assert.Equal("Charlie", profile.Name);
        Assert.Equal("Charlie may read my contacts, but not my interactions.", profile.PolicyText);
        Assert.Equal(["Contact", "ContactIdentity"], profile.AllowedTables);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("unknown-share")]
    public async Task GetCurrentProfileAsync_WithoutMatchingShare_ReturnsNull(string? shareId)
    {
        await using var fixture = await ManagementDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, shareId);

        Assert.Null(await provider.GetCurrentProfileAsync());
    }

    [Theory]
    [InlineData("charlie-key", true)]
    [InlineData("wrong-key", false)]
    public async Task GetProfileByApiKeyAsync_ResolvesOnlyKnownKeys(string apiKey, bool expectProfile)
    {
        await using var fixture = await ManagementDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(CreateGrant());
        var provider = CreateProvider(fixture, shareId: null);

        var profile = await provider.GetProfileByApiKeyAsync(apiKey);

        Assert.Equal(expectProfile, profile is not null);
    }

    private sealed class StubShareContext(string? shareId) : IShareContext
    {
        public string? ShareId => shareId;
    }
}
