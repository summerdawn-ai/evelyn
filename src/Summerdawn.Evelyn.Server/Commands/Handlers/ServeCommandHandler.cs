using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Hosts the selected Evelyn web surfaces.
/// </summary>
internal static class ServeCommandHandler
{
    /// <summary>
    /// Builds and runs the selected web surfaces until cancellation.
    /// </summary>
    internal static async Task ServeAsync(ServerFeatures features, int? requestedPort, string[] settings, bool noDefaultSettings, bool verbose, string? apiBaseUrl,
        CancellationToken cancellationToken)
    {
        int port = ServerPortSelector.Select(requestedPort);
        var app = WebApplicationFactory.Build(features, port, settings, noDefaultSettings, verbose, apiBaseUrl);
        await app.StartAsync(cancellationToken);
        app.LogEndpointUrls(features);
        if (features.HasFlag(ServerFeatures.Api))
        {
            app.LogAuthentication();
        }

        await app.WaitForShutdownAsync(cancellationToken);
    }
}
