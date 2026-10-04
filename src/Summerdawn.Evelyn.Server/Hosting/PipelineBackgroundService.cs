namespace Summerdawn.Evelyn.Server.Hosting;

/// <summary>
/// Runs the configured pipeline operation for the lifetime of the web host.
/// </summary>
internal sealed class PipelineBackgroundService(Func<CancellationToken, Task> runPipeline, IHostApplicationLifetime lifetime) : BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        // Cancel immediately on host stopping, even if another hosted service delays our StopAsync.
        using var shutdown = CancellationTokenSource.CreateLinkedTokenSource(stoppingToken, lifetime.ApplicationStopping);
        try
        {
            await runPipeline(shutdown.Token);
        }
        catch (OperationCanceledException) when (shutdown.IsCancellationRequested)
        {
            // Requested shutdown is expected; unexpected cancellations and failures still fault the background task.
        }
        finally
        {
            // A completed or failed pipeline must not leave the web host running without its processing loop.
            lifetime.StopApplication();
        }
    }
}
