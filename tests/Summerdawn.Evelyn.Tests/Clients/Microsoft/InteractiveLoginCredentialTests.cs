using Azure.Identity;

using Microsoft.Identity.Client;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Tests.Clients.Microsoft;

public sealed class InteractiveLoginCredentialTests : IDisposable
{
    private readonly AuthenticationDatabaseFixture database = new();

    [Fact]
    public async Task GetTokenAsync_WithoutLogin_RequiresExplicitLoginWithoutCreatingCache()
    {
        var credential = CreateCredential();

        var exception = await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
            credential.GetTokenAsync(new TokenRequestContext(["https://graph.microsoft.com/.default"]), CancellationToken.None).AsTask());

        Assert.Contains("evelyn login connector Microsoft", exception.Message);
        Assert.Null(await database.ReadAsync());
    }

    [Theory]
    [InlineData("https://management.azure.com/.default")]
    [InlineData("https://graph.microsoft.com/Mail.Read")]
    public async Task GetTokenAsync_WithUnsupportedScope_RejectsRequest(string scope)
    {
        var credential = CreateCredential();

        await Assert.ThrowsAsync<ArgumentException>(() =>
            credential.GetTokenAsync(new TokenRequestContext([scope]), CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task GetTokenAsync_WhenCancelled_PropagatesCancellation()
    {
        var credential = CreateCredential();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            credential.GetTokenAsync(new TokenRequestContext(["https://graph.microsoft.com/.default"]), new CancellationToken(true)).AsTask());
    }

    [Fact]
    public void GetToken_WithoutLogin_RequiresExplicitLogin()
    {
        var credential = CreateCredential();

        Assert.Throws<AuthenticationFailedException>(() =>
            credential.GetToken(new TokenRequestContext(["https://graph.microsoft.com/.default"]), CancellationToken.None));
    }

    private InteractiveLoginCredential CreateCredential()
    {
        var application = PublicClientApplicationBuilder.Create("cfd41d5c-3902-4a98-8d74-f6a548a16270").WithAuthority(AzureCloudInstance.AzurePublic, "common").Build();
        return new InteractiveLoginCredential(new MicrosoftGraphAuthenticationSession(application,
            new CredentialStore(database), new CredentialProtection(_ => throw new InvalidOperationException("No OS storage should be accessed.")),
            new SystemWebViewOptions(), NullLogger<MicrosoftGraphAuthenticationSession>.Instance));
    }

    public void Dispose() => database.Dispose();
}
