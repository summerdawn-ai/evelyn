using Azure.Core;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Provides delegated Microsoft Graph credentials through explicit browser or device-code login.
/// </summary>
/// <remarks>
/// Leverages <see cref="MicrosoftGraphAuthenticationSession"/> to acquire tokens silently after explicit login.
/// </remarks>
internal sealed class InteractiveLoginCredential(MicrosoftGraphAuthenticationSession session) : TokenCredential
{
    /// <inheritdoc />
    public override AccessToken GetToken(TokenRequestContext requestContext, CancellationToken cancellationToken) =>
        GetTokenAsync(requestContext, cancellationToken).AsTask().GetAwaiter().GetResult();

    /// <inheritdoc />
    public override ValueTask<AccessToken> GetTokenAsync(TokenRequestContext requestContext, CancellationToken cancellationToken)
    {
        if (requestContext.Scopes.Length != 1 || requestContext.Scopes[0] != "https://graph.microsoft.com/.default")
        {
            throw new ArgumentException("The interactive login credential only supports Microsoft Graph's default scope.", nameof(requestContext));
        }

        return new ValueTask<AccessToken>(session.AcquireTokenAsync(cancellationToken));
    }
}
