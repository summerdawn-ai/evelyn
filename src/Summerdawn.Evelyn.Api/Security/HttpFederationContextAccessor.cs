using System.Security.Claims;

using Microsoft.Agents.AI.Hosting;

using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Api.Security;

/// <summary>
/// Provides the authenticated federation context from the current HTTP request.
/// </summary>
internal sealed class HttpFederationContextAccessor(IHttpContextAccessor httpContextAccessor) : AgentIsolationKeyProvider, IFederationContextAccessor
{
    /// <inheritdoc />
    public override ValueTask<string?> GetIsolationKeyAsync(CancellationToken cancellationToken = default) =>
        ValueTask.FromResult<string?>(FederationContext is { } caller ? $"grant:{caller.FederationGrantId}" : "owner");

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
