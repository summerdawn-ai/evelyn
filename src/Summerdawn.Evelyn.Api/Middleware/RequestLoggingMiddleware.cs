namespace Summerdawn.Evelyn.Api.Middleware;

/// <summary>
/// Logs a concise entry when a request reaches a mapped API endpoint.
/// </summary>
internal sealed class RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
{
    /// <summary>
    /// Logs the matched endpoint and forwards the request.
    /// </summary>
    public async Task InvokeAsync(HttpContext context)
    {
        // The dashboard's generic fallback is also a RouteEndpoint; ignore catch-all routes so unknown paths are not logged as API calls.
        if (context.GetEndpoint() is RouteEndpoint endpoint
            && !endpoint.RoutePattern.Parameters.Any(static parameter => parameter.IsCatchAll))
        {
            logger.LogInformation("Received request on endpoint {Endpoint}.", endpoint.DisplayName ?? "an unnamed endpoint");
        }

        await next(context);
    }
}
