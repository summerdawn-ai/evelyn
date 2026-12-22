using Microsoft.Extensions.DependencyInjection;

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
            ? handler.LogoutAsync(connectorName, CancellationToken.None)
            : handler.LoginAsync(connectorName, deviceCode: false, unencrypted: false, CancellationToken.None));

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
            ? handler.LogoutAsync(connectorName, CancellationToken.None)
            : handler.LoginAsync(connectorName, deviceCode: false, unencrypted: false, CancellationToken.None));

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
            ? handler.LogoutAsync(connectorName, CancellationToken.None)
            : handler.LoginAsync(connectorName, deviceCode: true, unencrypted: false, CancellationToken.None));
    }
}
