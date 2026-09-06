using System.Security.Claims;

using Summerdawn.Evelyn.Sharing;

namespace Summerdawn.Evelyn.Api.Sharing;

/// <summary>
/// Authenticates external share callers by API key and puts the resolved share identity into the request context.
/// </summary>
/// <remarks>
/// Authentication happens here, at the HTTP layer, so the shared agent never has to interpret credentials.
/// Downstream, <see cref="HttpContextShareContext"/> exposes the resolved share to the restricted tools.
/// </remarks>
public sealed class ShareApiKeyMiddleware(RequestDelegate next, IShareProfileProvider shareProfileProvider, ILogger<ShareApiKeyMiddleware> logger)
{
    /// <summary>
    /// Identifies the route prefix that serves external share callers.
    /// </summary>
    public const string SharePathPrefix = "/api/a2a/share";

    /// <summary>
    /// Identifies the claim that carries the authenticated share grant identifier.
    /// </summary>
    public const string ShareIdClaimType = "evelyn:share_id";

    private const string ApiKeyHeaderName = "X-Api-Key";

    /// <summary>
    /// Rejects requests without a known share API key and attaches the share claims to accepted requests.
    /// </summary>
    /// <param name="context">The current HTTP context.</param>
    public async Task InvokeAsync(HttpContext context)
    {
        if (!context.Request.Headers.TryGetValue(ApiKeyHeaderName, out var apiKeyValues) || string.IsNullOrWhiteSpace(apiKeyValues.ToString()))
        {
            logger.LogWarning("Rejected a share request to {Path} because it carried no API key.", context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            return;
        }

        var profile = await shareProfileProvider.GetProfileByApiKeyAsync(apiKeyValues.ToString(), context.RequestAborted);
        if (profile is null)
        {
            logger.LogWarning("Rejected a share request to {Path} because the API key did not match an approved share.", context.Request.Path);
            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            return;
        }

        // The claims identify the caller for the rest of the pipeline; the API key itself is not carried forward.
        var identity = new ClaimsIdentity([new Claim(ShareIdClaimType, profile.ShareId), new Claim(ClaimTypes.Name, profile.Name)], ApiKeyHeaderName);
        context.User = new ClaimsPrincipal(identity);
        logger.LogInformation("Accepted a share request to {Path} for share {ShareName}.", context.Request.Path, profile.Name);

        await next(context);
    }
}
