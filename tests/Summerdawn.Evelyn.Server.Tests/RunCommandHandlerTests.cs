using Summerdawn.Evelyn.Server.Commands;

namespace Summerdawn.Evelyn.Server.Tests;

public sealed class RunCommandHandlerTests
{
    [Fact]
    public async Task RunUntilStoppedAsync_WhenServerStops_CancelsPipelineAndReturns()
    {
        var pipelineStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);

        await RunCommandHandler.RunUntilStoppedAsync(async cancellationToken =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            finally
            {
                pipelineStopped.TrySetResult();
            }
        }, _ => Task.CompletedTask, CancellationToken.None);

        await pipelineStopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunUntilStoppedAsync_WhenActivityFails_CancelsOtherAndPropagatesFailure(bool pipelineFails)
    {
        var peerStopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        Task Fail(CancellationToken _) => Task.FromException(new InvalidOperationException("Simulated host failure."));

        async Task WaitForStopAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            finally
            {
                peerStopped.TrySetResult();
            }
        }

        Func<CancellationToken, Task> runPipeline = pipelineFails ? Fail : WaitForStopAsync;
        Func<CancellationToken, Task> runServer = pipelineFails ? WaitForStopAsync : Fail;
        var exception = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            RunCommandHandler.RunUntilStoppedAsync(runPipeline, runServer, CancellationToken.None));

        Assert.Equal("Simulated host failure.", exception.Message);
        await peerStopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }

    [Fact]
    public async Task RunUntilStoppedAsync_WhenCallerCancels_StopsBothAndReturns()
    {
        using var cancellation = new CancellationTokenSource();
        var stoppedActivities = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        int stoppedCount = 0;

        async Task WaitForStopAsync(CancellationToken cancellationToken)
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            }
            finally
            {
                if (Interlocked.Increment(ref stoppedCount) == 2)
                {
                    stoppedActivities.TrySetResult();
                }
            }
        }

        var run = RunCommandHandler.RunUntilStoppedAsync(WaitForStopAsync, WaitForStopAsync, cancellation.Token);
        cancellation.Cancel();

        await run.WaitAsync(TimeSpan.FromSeconds(5));
        await stoppedActivities.Task.WaitAsync(TimeSpan.FromSeconds(5));
    }
}
