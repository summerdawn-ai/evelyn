using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Hosts the Server surfaces while continuously running the pipeline.
/// </summary>
internal static class RunCommandHandler
{
    /// <summary>
    /// Starts the Server surfaces and runs the pipeline until cancellation.
    /// </summary>
    internal static async Task RunAsync(int? port, TimeSpan interval, string[] settings, bool noDefaultSettings, bool verbose,
        CancellationToken cancellationToken)
    {
        int selectedPort = ServerPortSelector.Select(port);
        await using var app = WebApplicationFactory.Build(ServerFeatures.All, selectedPort, apiBaseUrl: null, settings, noDefaultSettings, verbose, pipelineInterval: interval);
        await app.RunEvelynAsync(ServerFeatures.All, cancellationToken);
    }
}
