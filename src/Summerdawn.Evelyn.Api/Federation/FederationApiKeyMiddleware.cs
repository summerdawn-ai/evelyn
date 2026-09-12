using System.Security.Claims;

using Summerdawn.Evelyn.Api.Security;
using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Api.Federation;

/// <summary>
/// Authenticates federation callers by API key and puts the resolved federation grant identity into the request context.
/// </summary>
/// <remarks>
/// Authentication happens here, at the HTTP layer, so the federation agent never has to interpret credentials.
/// Downstream, <see cref="HttpFederationContextAccessor"/> exposes the resolved grant to federation tools.
/// </remarks>
public sealed class FederationApiKeyMiddleware(RequestDelegate next, IFederationGrantProvider federationGrantProvider, ILogger<FederationApiKeyMiddleware> logger)
{
    /// <summary>
    /// Identifies the route prefix that serves external federation callers.
    /// </summary>
    public const string FederationPathPrefix = "/api/a2a/federation";

    /// <summary>
    /// Identifies the claim that carries the authenticated federation grant identifier.
    /// </summary>
    public const string FederationGrantIdClaimType = "evelyn:federation_grant_id";

    private const string ApiKeyHeaderName = "X-Api-Key";

    /// <summary>
    /// Rejects requests without a known federation API key and attaches federation claims to accepted requests.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue(ApiKeyHeaderName, out var apiKeyValues) || string.IsNullOrWhiteSpace(apiKeyValues.ToString()))
        {
            logger.LogWarning("Rejected a request to the federation endpoint because it carried no API key.");
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var federationGrant = await federationGrantProvider.GetGrantByApiKeyAsync(apiKeyValues.ToString(), context.RequestAborted);
        if (federationGrant is null)
        {
            logger.LogWarning("Rejected a request to the federation endpoint because the API key did not match an approved federation grant.");
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        // The claims identify the caller for the rest of the pipeline; the API key itself is not carried forward.
        var identity = new ClaimsIdentity([new Claim(FederationGrantIdClaimType, federationGrant.FederationGrantId), new Claim(ClaimTypes.Name, federationGrant.Name)], ApiKeyHeaderName);
        context.User = new ClaimsPrincipal(identity);
        logger.LogInformation("Accepted a request to the federation endpoint for grant {FederationGrantName}.", federationGrant.Name);

        await next(context);
    }
}
