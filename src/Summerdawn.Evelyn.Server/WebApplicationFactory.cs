using Summerdawn.Evelyn.Api.DependencyInjection;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;
using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server;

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
    /// <param name="settingsFileNames">Explicit settings files applied in argument order.</param>
    /// <param name="noDefaultSettings">Whether to skip embedded defaults.</param>
    /// <param name="verboseSettings">Whether to apply verbose logging settings.</param>
    /// <param name="apiBaseUrl">The API base URL for dashboard-only hosting.</param>
    /// <returns>The configured web application.</returns>
    internal static WebApplication Build(ServerFeatures features, int port, string[] settingsFileNames, bool noDefaultSettings, bool verboseSettings,
        string? apiBaseUrl)
    {
        var builder = WebApplication.CreateBuilder();
        builder.WebHost.UseUrls($"http://localhost:{port}");

        // The dashboard is a referenced WebAssembly project. Its static assets
        // are described by the Server's generated static-web-assets manifest,
        // which must be enabled when this host is created outside the normal
        // ASP.NET project template.
        builder.WebHost.UseStaticWebAssets();

        builder.Configuration.AddEvelynSettings<AssemblyMarker>(noDefaultSettings, noApplicationDataSettings: false, settingsFileNames, verboseSettings);

        builder.Logging.AddEvelynLogging(builder.Configuration);

        if (features.HasFlag(ServerFeatures.Api))
        {
            // Register core Evelyn services.
            builder.Services.AddEvelynServices(builder.Configuration);

            // Register REST API and agent-protocol services.
            builder.Services.AddEvelynApi(builder.Configuration);
        }

        var app = builder.Build();

        // Map the dashboard endpoints before API composition adds its first
        // endpoint. WebApplication captures its endpoint data sources when it
        // creates the routing pipeline; mapping the dashboard later leaves its
        // fingerprinted WebAssembly assets unreachable.
        if (features.HasFlag(ServerFeatures.Dashboard))
        {
            // Provide the API base URL before static-asset endpoints can short-circuit the request.
            app.UseDynamicAppSettings(apiBaseUrl);

            app.MapStaticAssets().ShortCircuit();
            app.MapFallbackToFile("index.html");
        }

        app.UseRouting();

        if (features.HasFlag(ServerFeatures.Api))
        {
            // Map REST API and agent-protocol endpoints.
            app.MapEvelynApi();
        }

        if (features.HasFlag(ServerFeatures.Dashboard))
        {
            // Serve the compiled dashboard application and its framework files.
            app.UseBlazorFrameworkFiles();
            app.UseStaticFiles();
        }

        app.UseEndpoints(_ => { });

        return app;
    }

    private sealed class AssemblyMarker;
}
