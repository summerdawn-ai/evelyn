using System.Security.Claims;

using Summerdawn.Evelyn.Sharing;

namespace Summerdawn.Evelyn.Api.Sharing;

/// <summary>
/// Exposes the share identity that <see cref="ShareApiKeyMiddleware"/> authenticated for the current HTTP request.
/// </summary>
/// <remarks>
/// The identity is read from the request principal, so share tools cannot be redirected to another share by
/// anything the external caller writes in a message.
/// </remarks>
public sealed class HttpContextShareContext(IHttpContextAccessor httpContextAccessor) : IShareContext
{
    /// <inheritdoc />
    public string? ShareId => httpContextAccessor.HttpContext?.User.FindFirstValue(ShareApiKeyMiddleware.ShareIdClaimType);
}
