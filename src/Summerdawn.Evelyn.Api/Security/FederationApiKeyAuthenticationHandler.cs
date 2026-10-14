using System.Security.Claims;
using System.Text.Encodings.Web;

using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Authenticates federation callers with API keys registered in the application database.
/// </summary>
internal sealed class FederationApiKeyAuthenticationHandler(IFederationGrantProvider federationGrantProvider, IOptionsMonitor<ApiKeyAuthenticationOptions> options,
  ILoggerFactory logger, UrlEncoder encoder) : AuthenticationHandler<ApiKeyAuthenticationOptions>(options, logger, encoder)
{
    /// <inheritdoc />
    protected override async Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        string? apiKey = Request.Headers[Options.HeaderName].FirstOrDefault();

        // No key means this scheme has no credentials; the required federation policy challenges the request with HTTP 401.
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return AuthenticateResult.NoResult();
        }

        // Look up the presented key in the database so only a registered federation grant can authenticate.
        var federationGrant = await federationGrantProvider.GetGrantByApiKeyAsync(apiKey, Context.RequestAborted);
        if (federationGrant is null)
        {
            return AuthenticateResult.Fail("The federation API key is invalid.");
        }

        // Preserve the grant ID for HttpFederationContextAccessor; downstream federation services use it as their request context.
        var identity = new ClaimsIdentity(
            [new Claim(FederationAuthenticationDefaults.FederationGrantIdClaimType, federationGrant.FederationGrantId), new Claim(ClaimTypes.Name, federationGrant.Name)],
            Scheme.Name);
        return AuthenticateResult.Success(new AuthenticationTicket(new ClaimsPrincipal(identity), Scheme.Name));
    }
}
