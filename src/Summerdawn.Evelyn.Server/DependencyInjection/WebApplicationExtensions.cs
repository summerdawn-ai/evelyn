using Summerdawn.Evelyn.Server.Hosting;

namespace Summerdawn.Evelyn.Server.DependencyInjection;

/// <summary>
/// Provides web-application extensions for hosting Evelyn from the Server CLI.
/// </summary>
internal static class WebApplicationExtensions
{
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
