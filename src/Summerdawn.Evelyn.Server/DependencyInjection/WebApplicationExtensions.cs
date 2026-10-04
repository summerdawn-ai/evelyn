using System.Text.Json;

using Summerdawn.Evelyn.Server.Hosting;

namespace Summerdawn.Evelyn.Server.DependencyInjection;

/// <summary>
/// Provides web-application extensions for hosting Evelyn from the Server CLI.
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

    /// <summary>
    /// Starts the web host, reports its configuration, and waits for shutdown while
    /// preserving unexpected background-pipeline failures for the CLI exit code.
    /// </summary>
    /// <param name="app">The configured web application to start. The caller owns its disposal.</param>
    /// <param name="features">The hosted web surfaces whose endpoints and API authentication should be reported.</param>
    /// <param name="cancellationToken">The command cancellation token used for startup and to request host shutdown.</param>
    /// <returns>A task representing the host lifecycle and observation of any completed background-pipeline task.</returns>
    /// <remarks>
    /// A stop request during startup proceeds through host shutdown. Completed pipeline failures propagate to the caller
    /// so the CLI can report failure; unfinished pipeline work is not awaited again after the host shutdown wait ends.
    /// </remarks>
    internal static async Task RunEvelynAsync(this WebApplication app, ServerFeatures features, CancellationToken cancellationToken)
    {
        // Register callback to report cancellation in case of host shutdown.
        var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(WebApplicationExtensions).FullName!);
        using var shutdownMessage = app.Lifetime.ApplicationStopping.Register(() => logger.LogInformation("Execution is stopping."));

        try
        {
            try
            {
                await app.StartAsync(cancellationToken);
                app.LogEndpointUrls(features);
                if (features.HasFlag(ServerFeatures.Api))
                {
                    app.LogAuthentication();
                }
            }
            catch (OperationCanceledException) when (app.Lifetime.ApplicationStopping.IsCancellationRequested)
            {
                // A stop request during startup, including an unhandled pipeline failure, can cancel host startup.
                // Continue through host shutdown; a failed pipeline task is rethrown below.
            }

            await app.WaitForShutdownAsync(cancellationToken);
        }
        finally
        {
            // The host logs unhandled background failures and stops, but does not propagate them to the command.
            // Rethrow a completed pipeline failure so the CLI returns exit code 1, even if host startup or shutdown threw.
            // Do not await unfinished work after the host's shutdown budget expires.
            if (app.Services.GetService<PipelineBackgroundService>()?.ExecuteTask is { IsCompleted: true } pipeline)
            {
                await pipeline;
            }
        }
    }

}
