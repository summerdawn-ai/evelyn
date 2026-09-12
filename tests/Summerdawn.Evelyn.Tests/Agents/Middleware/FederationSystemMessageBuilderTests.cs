using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Middleware;
using Summerdawn.Evelyn.Database.App;
using Summerdawn.Evelyn.Federation;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Agents.Middleware;

public sealed class FederationSystemMessageBuilderTests
{
    [Theory]
    [InlineData("grant-contacts", "Contacts caller", "Contacts only")]
    [InlineData("grant-interactions", "Interactions caller", "Interactions only")]
    public async Task BuildGrantMessageAsync_UsesCurrentAuthenticatedGrant(string grantId, string grantName, string policyText)
    {
        await using var fixture = await AppDatabaseFixture.CreateAsync();
        await fixture.SeedAsync(
            new FederationGrantEntity { Id = "grant-contacts", Name = "Contacts caller", ApiKey = "contacts-key", PolicyText = "Contacts only" },
            new FederationGrantEntity { Id = "grant-interactions", Name = "Interactions caller", ApiKey = "interactions-key", PolicyText = "Interactions only" });
        var grantProvider = new FederationGrantProvider(fixture.CreateDbContextFactory(), new StubFederationContextAccessor(grantId), NullLogger<FederationGrantProvider>.Instance);
        using var services = new ServiceCollection()
            .AddSingleton(fixture.CreateDbContextFactory())
            .AddSingleton<IFederationGrantProvider>(grantProvider)
            .BuildServiceProvider();

        var message = await FederationSystemMessageBuilder.BuildGrantMessageAsync(services, CancellationToken.None);

        Assert.Equal(ChatRole.System, message.Role);
        Assert.Contains(grantName, message.Text);
        Assert.Contains(policyText, message.Text);
    }

    private sealed class StubFederationContextAccessor(string federationGrantId) : IFederationContextAccessor
    {
        public FederationContext FederationContext => new(federationGrantId);
    }
}
