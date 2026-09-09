using System.Security.Claims;

using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Api.Federation;

/// <summary>
/// Exposes the federation grant identity that <see cref="FederationApiKeyMiddleware"/> authenticated for the current HTTP request.
/// </summary>
/// <remarks>
/// The identity is read from the request principal, so federation tools cannot be redirected to another grant by
/// anything the external caller writes in a message.
/// </remarks>
public sealed class HttpFederationContext(IHttpContextAccessor httpContextAccessor) : IFederationContext
{
    /// <inheritdoc />
    public string? FederationGrantId => httpContextAccessor.HttpContext?.User.FindFirstValue(FederationApiKeyMiddleware.FederationGrantIdClaimType);
}
