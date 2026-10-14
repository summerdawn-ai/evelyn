using System.Security.Claims;

using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Provides the authenticated federation context from the current HTTP request.
/// </summary>
internal sealed class HttpFederationContextAccessor(IHttpContextAccessor httpContextAccessor) : IFederationContextAccessor
{
    /// <inheritdoc />
    public FederationContext? FederationContext
    {
        get
        {
            // FederationApiKeyAuthenticationHandler places the validated grant ID in the principal; do not trust a request-supplied ID.
            string? federationGrantId = httpContextAccessor.HttpContext?.User.FindFirstValue(FederationAuthenticationDefaults.FederationGrantIdClaimType);
            return string.IsNullOrWhiteSpace(federationGrantId) ? null : new FederationContext(federationGrantId);
        }
    }
}
