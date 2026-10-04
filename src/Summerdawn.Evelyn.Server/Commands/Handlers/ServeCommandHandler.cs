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
    internal static async Task ServeAsync(ServerFeatures features, int? requestedPort, string? apiBaseUrl,
        string[] settings, bool noDefaultSettings, bool verbose, CancellationToken cancellationToken)
    {
        int port = ServerPortSelector.Select(requestedPort);
        await using var app = WebApplicationFactory.Build(features, port, apiBaseUrl, settings, noDefaultSettings, verbose);
        await app.RunEvelynAsync(features, cancellationToken);
    }
}
