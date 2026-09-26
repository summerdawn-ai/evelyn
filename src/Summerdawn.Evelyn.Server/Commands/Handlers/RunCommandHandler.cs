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
        await using var provider = ServiceProviderFactory.Build(settings, noDefaultSettings, verbose);
        var pipeline = provider.GetRequiredService<PipelineCommandHandler>();
        await RunUntilStoppedAsync(token => pipeline.RunAsync(interval, token),
            token => ServeCommandHandler.ServeAsync(ServerFeatures.All, port, settings, noDefaultSettings, verbose, apiBaseUrl: null, token),
            cancellationToken);
    }

    /// <summary>
    /// Runs both host activities until either stops, then cancels and observes the other.
    /// </summary>
    internal static async Task RunUntilStoppedAsync(Func<CancellationToken, Task> runPipeline, Func<CancellationToken, Task> runServer,
        CancellationToken cancellationToken)
    {
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var pipeline = runPipeline(shutdown.Token);
        var server = runServer(shutdown.Token);
        var firstToStop = await Task.WhenAny(pipeline, server);
        shutdown.Cancel();

        try
        {
            await Task.WhenAll(pipeline, server);
        }
        catch (OperationCanceledException) when (!pipeline.IsFaulted && !server.IsFaulted
            && (cancellationToken.IsCancellationRequested || ReferenceEquals(firstToStop, server) && server.IsCompletedSuccessfully))
        {
            // Caller cancellation and an orderly host shutdown are expected; task failures still propagate.
        }
    }
}
