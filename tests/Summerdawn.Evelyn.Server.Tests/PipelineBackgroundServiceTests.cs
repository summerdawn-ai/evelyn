using System.Collections.Concurrent;
using System.Diagnostics;

using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Server.DependencyInjection;
using Summerdawn.Evelyn.Server.Hosting;

namespace Summerdawn.Evelyn.Server.Tests;

public sealed class PipelineBackgroundServiceTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Build_WhenRunIsSelected_RegistersPipelineOnlyInRunHost(bool run)
    {
        await using var app = WebApplicationFactory.Build(
            ServerFeatures.Api, 0, null, [], noDefaultSettings: false, verbose: false, pipelineInterval: run ? TimeSpan.FromMinutes(15) : null);

        var pipeline = app.Services.GetService<PipelineBackgroundService>();
        Assert.Equal(run, pipeline is not null);
        if (pipeline is not null)
        {
            Assert.Contains(app.Services.GetServices<IHostedService>(), service => ReferenceEquals(service, pipeline));
        }

        Assert.Equal(TimeSpan.FromSeconds(10), app.Services.GetRequiredService<IOptions<HostOptions>>().Value.ShutdownTimeout);
    }

    [Fact]
    public async Task ApplicationStopping_CancelsPipelineBeforeHostedStopAsync()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        await using var app = BuildApplication(async token =>
        {
            started.SetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                stopped.SetResult();
            }
        });

        await app.StartAsync();
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        app.Lifetime.StopApplication();

        await stopped.Task.WaitAsync(TimeSpan.FromSeconds(5));
        await app.StopAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RunAsync_WhenShutdownIsRequested_CancelsAndAwaitsPipeline(bool cancelCaller)
    {
        using var logger = new RecordingLogger();
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stopped = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        await using var app = BuildApplication(async token =>
        {
            started.SetResult();
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            finally
            {
                stopped.SetResult();
            }
        }, logger: logger);

        var run = app.RunEvelynAsync(ServerFeatures.None, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        if (cancelCaller)
        {
            cancellation.Cancel();
        }
        else
        {
            app.Lifetime.StopApplication();
        }

        await run.WaitAsync(TimeSpan.FromSeconds(5));
        Assert.True(stopped.Task.IsCompletedSuccessfully);
        Assert.Single(logger.Messages, message => message == "Execution is stopping.");
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task RunAsync_WhenPipelineFails_PropagatesFailure(bool unexpectedCancellation)
    {
        await using var app = BuildApplication(_ => unexpectedCancellation
            ? Task.FromCanceled(new CancellationToken(canceled: true))
            : Task.FromException(new InvalidOperationException("Simulated pipeline failure.")));

        var run = app.RunEvelynAsync(ServerFeatures.None, CancellationToken.None);
        if (unexpectedCancellation)
        {
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => run.WaitAsync(TimeSpan.FromSeconds(5)));
        }
        else
        {
            var exception = await Assert.ThrowsAsync<InvalidOperationException>(() => run.WaitAsync(TimeSpan.FromSeconds(5)));
            Assert.Equal("Simulated pipeline failure.", exception.Message);
        }

        Assert.True(app.Lifetime.ApplicationStopped.IsCancellationRequested);
    }

    [Fact]
    public async Task RunAsync_WhenPipelineCompletes_StopsHostAndReturns()
    {
        await using var app = BuildApplication(_ => Task.CompletedTask);

        await app.RunEvelynAsync(ServerFeatures.None, CancellationToken.None).WaitAsync(TimeSpan.FromSeconds(5));

        Assert.True(app.Lifetime.ApplicationStopped.IsCancellationRequested);
    }

    [Fact]
    public async Task RunAsync_WhenPipelineIgnoresCancellation_DoesNotWaitBeyondHostShutdownBudget()
    {
        var started = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        using var cancellation = new CancellationTokenSource();
        await using var app = BuildApplication(_ =>
        {
            started.SetResult();
            return release.Task;
        }, TimeSpan.FromMilliseconds(100));

        var pipeline = app.Services.GetRequiredService<PipelineBackgroundService>();
        var run = app.RunEvelynAsync(ServerFeatures.None, cancellation.Token);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(5));
        try
        {
            var duration = Stopwatch.StartNew();
            cancellation.Cancel();
            await run.WaitAsync(TimeSpan.FromSeconds(5));

            Assert.True(duration.Elapsed < TimeSpan.FromSeconds(5));
            Assert.False(pipeline.ExecuteTask!.IsCompleted);
        }
        finally
        {
            release.SetResult();
            await pipeline.ExecuteTask!.WaitAsync(TimeSpan.FromSeconds(5));
        }
    }

    private static WebApplication BuildApplication(Func<CancellationToken, Task> runPipeline, TimeSpan? shutdownTimeout = null, RecordingLogger? logger = null)
    {
        var builder = WebApplication.CreateBuilder();
        if (logger is not null)
        {
            builder.Logging.AddProvider(logger);
        }
        builder.WebHost.UseUrls("http://127.0.0.1:0");
        builder.Services.Configure<HostOptions>(options =>
            options.ShutdownTimeout = shutdownTimeout ?? TimeSpan.FromSeconds(Program.ShutdownTimeoutSeconds));
        builder.Services.AddSingleton(provider => new PipelineBackgroundService(runPipeline, provider.GetRequiredService<IHostApplicationLifetime>()));
        builder.Services.AddHostedService(provider => provider.GetRequiredService<PipelineBackgroundService>());
        return builder.Build();
    }

    private sealed class RecordingLogger : ILoggerProvider, ILogger
    {
        public ConcurrentQueue<string> Messages { get; } = new();

        public ILogger CreateLogger(string categoryName) => this;

        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;

        public bool IsEnabled(LogLevel logLevel) => true;

        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Messages.Enqueue(formatter(state, exception));

        public void Dispose()
        {
        }
    }
}
