using System.Text.Json;

namespace Summerdawn.Evelyn.Server.DependencyInjection;

/// <summary>
/// Provides web-application extensions for hosting the Evelyn dashboard from the Server CLI.
/// </summary>
internal static class WebApplicationExtensions
{
    /// <summary>
    /// Adds the runtime dashboard configuration middleware.
    /// </summary>
    /// <param name="app">The web application hosting the dashboard.</param>
    /// <param name="apiBaseUrl">
    /// The API base URL that the browser dashboard should use. An empty value makes the dashboard use
    /// its own browser origin, which is required when the dashboard and API are exposed through one
    /// public reverse-proxy or Cloudflared origin.
    /// </param>
    /// <returns>The same web application so additional middleware can be configured.</returns>
    /// <remarks>
    /// Blazor WebAssembly loads <c>appsettings.json</c> and the environment-specific settings file
    /// before the client application starts. The Server CLI cannot change the dashboard's compiled
    /// static files for each invocation, so this middleware supplies those two files at request time.
    /// It intercepts only the dashboard configuration paths; all other requests continue through the
    /// normal static-file and Blazor middleware.
    /// </remarks>
    internal static WebApplication UseDynamicAppSettings(this WebApplication app, string? apiBaseUrl)
    {
        app.Use(async (context, next) =>
        {
            if (context.Request.Path.Equals("/appsettings.json", StringComparison.OrdinalIgnoreCase)
                || context.Request.Path.Equals($"/appsettings.{app.Environment.EnvironmentName}.json", StringComparison.OrdinalIgnoreCase))
            {
                context.Response.ContentType = "application/json";
                string dashboardConfiguration = $"{{\"Api\":{{\"BaseUrl\":\"{JsonEncodedText.Encode(apiBaseUrl ?? string.Empty)}\"}}}}";
                await context.Response.WriteAsync(dashboardConfiguration);
                return;
            }

            await next();
        });

        return app;
    }
}
