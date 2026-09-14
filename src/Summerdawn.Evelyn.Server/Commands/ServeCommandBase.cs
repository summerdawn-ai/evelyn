using DotMake.CommandLine;

namespace Summerdawn.Evelyn.Server;

/// <summary>
/// Provides port configuration and execution for Server serve commands.
/// </summary>
internal abstract class ServeCommandBase(ServerFeatures features) : ServerCommandBase
{
    [CliOption(Description = "Port to listen on. If omitted, starts at 5002 and tries subsequent ports.")]
    public int? Port { get; set; }

    /// <summary>
    /// Builds and runs the selected web surfaces until cancellation.
    /// </summary>
    /// <param name="context">The command context that owns cancellation.</param>
    /// <param name="apiBaseUrl">The dashboard API base URL, when it runs separately.</param>
    protected async Task RunAsync(CliContext context, string? apiBaseUrl)
    {
        int port = ServerPortSelector.Select(Port);
        var app = WebApplicationFactory.Build(features, port, Settings, NoDefaultSettings, Verbose, apiBaseUrl);
        await app.StartAsync(context.CancellationToken);
        app.LogEndpointUrls(features);
        if (features.HasFlag(ServerFeatures.Api))
        {
            app.LogAuthentication();
        }
        await app.WaitForShutdownAsync(context.CancellationToken);
    }
}
