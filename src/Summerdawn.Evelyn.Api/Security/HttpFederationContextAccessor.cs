using System.Security.Claims;

using Summerdawn.Evelyn.Api.Federation;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Provides the authenticated federation context from the current HTTP request.
/// </summary>
public sealed class HttpFederationContextAccessor(IHttpContextAccessor httpContextAccessor) : IFederationContextAccessor
{
    /// <inheritdoc />
    public FederationContext? FederationContext
    {
        get
        {
            string? federationGrantId = httpContextAccessor.HttpContext?.User.FindFirstValue(FederationApiKeyMiddleware.FederationGrantIdClaimType);
            return string.IsNullOrWhiteSpace(federationGrantId) ? null : new FederationContext(federationGrantId);
        }
    }
}
