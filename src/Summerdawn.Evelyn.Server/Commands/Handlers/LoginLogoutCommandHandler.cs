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
    internal Task LoginAsync(string connectorName, bool deviceCode, bool unencrypted, CancellationToken cancellationToken) =>
        connectorName.ToLowerInvariant() switch
        {
            "microsoft" => LoginMicrosoftAsync(deviceCode, unencrypted, cancellationToken),
            "linkedin" => LoginLinkedInAsync(deviceCode, unencrypted, cancellationToken),
            _ => throw new ArgumentException($"Unsupported connector '{connectorName}'.", nameof(connectorName)),
        };

    private Task LoginMicrosoftAsync(bool deviceCode, bool unencrypted, CancellationToken cancellationToken)
    {
        var session = services.GetRequiredService<MicrosoftGraphAuthenticationSession>();
        return deviceCode
            ? session.LoginAsync(async result => await Console.Out.WriteLineAsync(result.Message), unencrypted, cancellationToken)
            : session.LoginBrowserAsync(unencrypted, cancellationToken);
    }

    private Task LoginLinkedInAsync(bool deviceCode, bool unencrypted, CancellationToken cancellationToken)
    {
        if (deviceCode)
        {
            throw new ArgumentException("LinkedIn requires browser login. Only Microsoft supports --device-code.");
        }

        return services.GetRequiredService<LinkedInAuthenticationSession>()
            .LoginAsync(LinkedInAuthenticationReceiver.AuthorizeAsync, unencrypted, cancellationToken);
    }

    /// <summary>
    /// Removes the configured connector's local login.
    /// </summary>
    internal Task LogoutAsync(string connectorName, CancellationToken cancellationToken) => connectorName.ToLowerInvariant() switch
    {
        "microsoft" => LogoutMicrosoftAsync(cancellationToken),
        "linkedin" => LogoutLinkedInAsync(cancellationToken),
        _ => throw new ArgumentException($"Unsupported connector '{connectorName}'.", nameof(connectorName)),
    };

    private Task LogoutMicrosoftAsync(CancellationToken cancellationToken) =>
        services.GetRequiredService<MicrosoftGraphAuthenticationSession>().LogoutAsync(cancellationToken);

    private Task LogoutLinkedInAsync(CancellationToken cancellationToken) =>
        services.GetRequiredService<LinkedInAuthenticationSession>().LogoutAsync(cancellationToken);
}
