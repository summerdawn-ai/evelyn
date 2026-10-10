using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Handles connector login and logout on the command-line surface.
/// </summary>
internal sealed class LoginLogoutCommandHandler(IServiceProvider services)
{
    /// <summary>
    /// Starts browser login by default or prints device-code instructions for headless sign-in.
    /// </summary>
    internal Task LoginAsync(string connectorName, bool deviceCode, bool unencrypted, CancellationToken cancellationToken)
    {
        var session = GetSession(connectorName);
        return deviceCode
            ? session.LoginAsync(async result => await Console.Out.WriteLineAsync(result.Message), unencrypted, cancellationToken)
            : session.LoginBrowserAsync(unencrypted, cancellationToken);
    }

    /// <summary>
    /// Removes the configured connector's local login.
    /// </summary>
    internal Task LogoutAsync(string connectorName, CancellationToken cancellationToken) => GetSession(connectorName).LogoutAsync(cancellationToken);

    private MicrosoftGraphAuthenticationSession GetSession(string connectorName)
    {
        if (!string.Equals(connectorName, "Microsoft", StringComparison.OrdinalIgnoreCase))
        {
            throw new ArgumentException($"Connector '{connectorName}' does not support login or logout. Currently supported connector: Microsoft.", nameof(connectorName));
        }

        return services.GetRequiredService<MicrosoftGraphAuthenticationSession>();
    }
}
