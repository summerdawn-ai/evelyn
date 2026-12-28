using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Handles connector and provider login and logout on the command-line surface.
/// </summary>
internal sealed class LoginLogoutCommandHandler(IServiceProvider services)
{
    /// <summary>
    /// Starts browser login by default or prints device-code instructions for headless sign-in.
    /// </summary>
    internal Task LoginConnectorAsync(string connectorName, bool deviceCode, bool unencrypted, CancellationToken cancellationToken) =>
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

        return services.GetRequiredService<LinkedInAuthenticationSession>().LoginBrowserAsync(unencrypted, cancellationToken);
    }

    /// <summary>
    /// Removes the configured connector's local login.
    /// </summary>
    internal Task LogoutConnectorAsync(string connectorName, CancellationToken cancellationToken) => connectorName.ToLowerInvariant() switch
    {
        "microsoft" => LogoutMicrosoftAsync(cancellationToken),
        "linkedin" => LogoutLinkedInAsync(cancellationToken),
        _ => throw new ArgumentException($"Unsupported connector '{connectorName}'.", nameof(connectorName)),
    };

    private Task LogoutMicrosoftAsync(CancellationToken cancellationToken) =>
        services.GetRequiredService<MicrosoftGraphAuthenticationSession>().LogoutAsync(cancellationToken);

    private Task LogoutLinkedInAsync(CancellationToken cancellationToken) =>
        services.GetRequiredService<LinkedInAuthenticationSession>().LogoutAsync(cancellationToken);

    /// <summary>
    /// Signs in to ChatGPT for the named provider.
    /// </summary>
    internal Task LoginProviderAsync(string name, bool unencrypted, CancellationToken cancellationToken)
    {
        var session = GetProviderSession(name);
        Console.Error.WriteLine("Sign in with ChatGPT in your browser to authorize Evelyn to use your plan for your own requests.");
        return session.LoginBrowserAsync(name, unencrypted, cancellationToken);
    }

    /// <summary>
    /// Signs out of the named provider and optionally removes its local registration.
    /// </summary>
    internal Task LogoutProviderAsync(string name, bool clear, CancellationToken cancellationToken) =>
        GetProviderSession(name).LogoutAsync(name, clear, cancellationToken);

    /// <summary>
    /// Validates the selected provider before resolving the session used to sign in or out.
    /// </summary>
    private ChatGptAuthenticationSession GetProviderSession(string name)
    {
        // API keys and anonymous endpoints have no browser session for these commands to manage.
        var options = services.GetRequiredService<IOptions<AgentFactoryOptions>>().Value;
        if (!options.Providers.TryGetValue(name, out var provider) || provider is not ResponsesProviderDefinition { UsesChatGpt: true } responses)
        {
            throw new CommandValidationException($"Configure '{name}' as a Responses provider with ChatGptLoginCredential before signing in or out.");
        }

        // Environment overrides can change the URL after configuration. Check it before opening a browser or revoking tokens.
        if (AgentProviderValidation.GetChatGptEndpointError(responses) is { } error)
        {
            throw new CommandValidationException(error);
        }
        return services.GetRequiredService<ChatGptAuthenticationSession>();
    }
}
