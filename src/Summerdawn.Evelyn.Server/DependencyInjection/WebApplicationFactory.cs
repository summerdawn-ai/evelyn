using Summerdawn.Evelyn.Api.DependencyInjection;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Dashboard.DependencyInjection;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Pipeline;
using Summerdawn.Evelyn.Server.Hosting;

namespace Summerdawn.Evelyn.Server.DependencyInjection;

/// <summary>
/// Builds one web application containing only the features selected by a Server command.
/// </summary>
internal static class WebApplicationFactory
{
    /// <summary>
    /// Builds the configured Server application and its single service provider.
    /// </summary>
    /// <param name="features">The web surfaces to register and map.</param>
    /// <param name="port">The port reserved for this Server host.</param>
    /// <param name="apiBaseUrl">The API base URL for dashboard-only hosting.</param>
    /// <param name="settings">Explicit settings files applied in argument order.</param>
    /// <param name="noDefaultSettings">Whether to skip embedded defaults.</param>
    /// <param name="verbose">Whether to apply verbose logging settings.</param>
    /// <param name="pipelineInterval">The pipeline repeat interval for run, or null for web-only serve commands.</param>
    /// <returns>The configured web application.</returns>
    internal static WebApplication Build(ServerFeatures features, int port, string? apiBaseUrl, string[] settings, bool noDefaultSettings, bool verbose,
        TimeSpan? pipelineInterval = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls($"http://localhost:{port}");

        builder.Configuration.AddEvelynSettings<Program.AssemblyMarker>(noDefaultSettings, noApplicationDataSettings: false, settings, verbose);

        builder.Logging.AddEvelynLogging(builder.Configuration);

        // Configure the shutdown timeout for the web host.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = TimeSpan.FromSeconds(Program.ShutdownTimeoutSeconds));

        if (features.HasFlag(ServerFeatures.Api))
        {
            // Register core Evelyn services.
            builder.Services.AddEvelynServices(builder.Configuration);

            // Register REST API and agent-protocol services.
            builder.Services.AddEvelynApi(builder.Configuration);
        }

        // If we are running the pipeline as well, host it alongside the web surfaces using the same service provider.
        // The background service delegates scheduling to the orchestrator; the host manages its startup and shutdown.
        if (pipelineInterval is { } interval)
        {
            builder.Services.AddSingleton(provider => new PipelineBackgroundService(
                token => provider.GetRequiredService<PipelineOrchestrator>().RunAsync(interval, token),
                provider.GetRequiredService<IHostApplicationLifetime>()));

            builder.Services.AddHostedService(provider => provider.GetRequiredService<PipelineBackgroundService>());
        }

        var app = builder.Build();

        if (features.HasFlag(ServerFeatures.Dashboard))
        {
            app.MapEvelynDashboard(apiBaseUrl);
        }

        app.UseRouting();

        if (features.HasFlag(ServerFeatures.Api))
        {
            // Map REST API and agent-protocol endpoints.
            app.MapEvelynApi();
        }

        app.UseEndpoints(_ => { });

        return app;
    }
}
