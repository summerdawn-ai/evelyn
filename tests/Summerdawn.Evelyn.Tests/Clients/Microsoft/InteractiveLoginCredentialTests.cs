using Azure.Identity;

using Microsoft.Identity.Client;

using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Tests.Clients.Microsoft;

public sealed class InteractiveLoginCredentialTests
{
    [Fact]
    public async Task GetTokenAsync_WithoutLogin_RequiresExplicitLoginWithoutCreatingCache()
    {
        string directory = Path.Combine(Path.GetTempPath(), $"evelyn-auth-{Guid.NewGuid():N}");
        var credential = CreateCredential(directory);

        var exception = await Assert.ThrowsAsync<AuthenticationFailedException>(() =>
            credential.GetTokenAsync(new TokenRequestContext(["https://graph.microsoft.com/.default"]), CancellationToken.None).AsTask());

        Assert.Contains("evelyn login connector Microsoft", exception.Message);
        Assert.False(Directory.Exists(directory));
    }

    [Theory]
    [InlineData("https://management.azure.com/.default")]
    [InlineData("https://graph.microsoft.com/Mail.Read")]
    public async Task GetTokenAsync_WithUnsupportedScope_RejectsRequest(string scope)
    {
        var credential = CreateCredential(Path.GetTempPath());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            credential.GetTokenAsync(new TokenRequestContext([scope]), CancellationToken.None).AsTask());
    }

    [Fact]
    public async Task GetTokenAsync_WhenCancelled_PropagatesCancellation()
    {
        var credential = CreateCredential(Path.GetTempPath());

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() =>
            credential.GetTokenAsync(new TokenRequestContext(["https://graph.microsoft.com/.default"]), new CancellationToken(true)).AsTask());
    }

    [Fact]
    public void GetToken_WithoutLogin_RequiresExplicitLogin()
    {
        var credential = CreateCredential(Path.Combine(Path.GetTempPath(), $"evelyn-auth-{Guid.NewGuid():N}"));

        Assert.Throws<AuthenticationFailedException>(() =>
            credential.GetToken(new TokenRequestContext(["https://graph.microsoft.com/.default"]), CancellationToken.None));
    }

    private static InteractiveLoginCredential CreateCredential(string directory)
    {
        var application = PublicClientApplicationBuilder.Create("cfd41d5c-3902-4a98-8d74-f6a548a16270").WithAuthority(AzureCloudInstance.AzurePublic, "common").Build();
        var options = Options.Create(new MicrosoftAuthenticationOptions { UserId = "user@example.com", CacheDirectory = directory, CacheName = "test" });
        return new InteractiveLoginCredential(new MicrosoftAuthenticationSession(application, options,
            () => throw new InvalidOperationException("No cache should be initialized without an explicit login."),
            new SystemWebViewOptions(), NullLogger<MicrosoftAuthenticationSession>.Instance));
    }
}
