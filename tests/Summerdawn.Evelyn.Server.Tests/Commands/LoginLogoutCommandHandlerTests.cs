using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests.Commands;

public sealed class LoginLogoutCommandHandlerTests
{
    [Theory]
    [InlineData("Microsoft", false)]
    [InlineData("microsoft", true)]
    [InlineData("MICROSOFT", false)]
    public async Task LoginAsyncAndLogoutAsync_WithMicrosoft_ResolvesSessionCaseInsensitively(string connectorName, bool logout)
    {
        var expected = new InvalidOperationException("The Microsoft session was resolved.");
        var services = new ServiceCollection();
        services.AddSingleton<MicrosoftGraphAuthenticationSession>(_ => throw expected);
        using var provider = services.BuildServiceProvider();
        var handler = new LoginLogoutCommandHandler(provider);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => logout
            ? handler.LogoutConnectorAsync(connectorName, CancellationToken.None)
            : handler.LoginConnectorAsync(connectorName, deviceCode: false, unencrypted: false, CancellationToken.None));

        Assert.Same(expected, exception);
    }

    [Theory]
    [InlineData("LinkedIn", false)]
    [InlineData("linkedin", true)]
    public async Task LoginAsyncAndLogoutAsync_WithLinkedIn_ResolvesSessionCaseInsensitively(string connectorName, bool logout)
    {
        var expected = new InvalidOperationException("The LinkedIn session was resolved.");
        var services = new ServiceCollection();
        services.AddTransient<LinkedInAuthenticationSession>(_ => throw expected);
        using var provider = services.BuildServiceProvider();
        var handler = new LoginLogoutCommandHandler(provider);

        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => logout
            ? handler.LogoutConnectorAsync(connectorName, CancellationToken.None)
            : handler.LoginConnectorAsync(connectorName, deviceCode: false, unencrypted: false, CancellationToken.None));

        Assert.Same(expected, exception);
    }

    [Theory]
    [InlineData("LinkedIn", false)]
    [InlineData("unknown", false)]
    [InlineData("unknown", true)]
    public async Task LoginAsyncAndLogoutAsync_WithUnsupportedConnector_RejectsBeforeResolvingMicrosoftSession(string connectorName, bool logout)
    {
        using var provider = new ServiceCollection().BuildServiceProvider();
        var handler = new LoginLogoutCommandHandler(provider);

        await Assert.ThrowsAsync<ArgumentException>(() => logout
            ? handler.LogoutConnectorAsync(connectorName, CancellationToken.None)
            : handler.LoginConnectorAsync(connectorName, deviceCode: true, unencrypted: false, CancellationToken.None));
    }

    [Theory]
    [InlineData("https://api.openai.com/v1/responses", "ChatGptLoginCredential", true)]
    [InlineData("https://api.openai.com/v1/responses", "ApiKeyCredential", false)]
    [InlineData("https://api.openai.com/v1", "ChatGptLoginCredential", false)]
    [InlineData("https://api.openai.com.example.org/v1/responses", "ChatGptLoginCredential", false)]
    [InlineData("http://api.openai.com/v1/responses", "ChatGptLoginCredential", false)]
    public async Task ProviderLoginAndLogout_OnlyResolveSessionForOpenAIResponses(string url, string credential, bool allowed)
    {
        var resolved = new InvalidOperationException("The ChatGPT session was resolved.");
        var services = new ServiceCollection();
        services.Configure<AgentFactoryOptions>(options => options.Providers["Plan"] = new ResponsesProviderDefinition
        {
            BaseUrl = url,
            Credential = new() { Type = credential }
        });
        services.AddSingleton<ChatGptAuthenticationSession>(_ => throw resolved);
        using var provider = services.BuildServiceProvider();
        var handler = new LoginLogoutCommandHandler(provider);

        var expected = allowed ? typeof(InvalidOperationException) : typeof(CommandValidationException);
        var login = await Assert.ThrowsAsync(expected, () => handler.LoginProviderAsync("plan", false, default));
        var logout = await Assert.ThrowsAsync(expected, () => handler.LogoutProviderAsync("PLAN", false, default));
        Assert.Equal(allowed, ReferenceEquals(resolved, login));
        Assert.Equal(allowed, ReferenceEquals(resolved, logout));
        Assert.Equal(login.Message, logout.Message, ignoreCase: true);
    }
}
