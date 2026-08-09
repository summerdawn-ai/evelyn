using System.Runtime.CompilerServices;

using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Tests.Agents;

public sealed class ThrottledChatClientTests
{
    [Fact]
    public async Task GetResponseAsync_WaitsForAnAvailableSession()
    {
        var innerClient = new BlockingChatClient();
        using var semaphore = new SemaphoreSlim(1, 1);
        using var client = new ThrottledChatClient(innerClient, semaphore);

        var firstCall = client.GetResponseAsync([]);
        await innerClient.FirstCallStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var secondCall = client.GetResponseAsync([]);
        await Task.Delay(50);

        Assert.False(secondCall.IsCompleted);
        Assert.Equal(1, innerClient.MaximumConcurrentCalls);

        innerClient.ReleaseCalls();
        await Task.WhenAll(firstCall, secondCall);
    }

    [Fact]
    public async Task GetStreamingResponseAsync_HoldsSessionUntilEnumerationCompletes()
    {
        var innerClient = new BlockingChatClient();
        using var semaphore = new SemaphoreSlim(1, 1);
        using var client = new ThrottledChatClient(innerClient, semaphore);

        var firstCall = CollectAsync(client.GetStreamingResponseAsync([]));
        await innerClient.FirstCallStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));

        var secondCall = CollectAsync(client.GetStreamingResponseAsync([]));
        await Task.Delay(50);

        Assert.False(secondCall.IsCompleted);

        innerClient.ReleaseCalls();
        await Task.WhenAll(firstCall, secondCall);
        Assert.Equal(1, innerClient.MaximumConcurrentCalls);
    }

    private static async Task<IReadOnlyList<ChatResponseUpdate>> CollectAsync(IAsyncEnumerable<ChatResponseUpdate> updates)
    {
        var collected = new List<ChatResponseUpdate>();
        await foreach (var update in updates)
        {
            collected.Add(update);
        }

        return collected;
    }

    private sealed class BlockingChatClient : IChatClient
    {
        private readonly TaskCompletionSource<bool> releaseCalls = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int activeCalls;

        public TaskCompletionSource<bool> FirstCallStarted { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public int MaximumConcurrentCalls { get; private set; }

        public async Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            CancellationToken cancellationToken = default)
        {
            int currentCalls = Interlocked.Increment(ref activeCalls);
            MaximumConcurrentCalls = Math.Max(MaximumConcurrentCalls, currentCalls);
            FirstCallStarted.TrySetResult(true);

            await releaseCalls.Task.WaitAsync(cancellationToken);
            Interlocked.Decrement(ref activeCalls);
            return new ChatResponse();
        }

        public async IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null,
            [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            int currentCalls = Interlocked.Increment(ref activeCalls);
            MaximumConcurrentCalls = Math.Max(MaximumConcurrentCalls, currentCalls);
            FirstCallStarted.TrySetResult(true);

            await releaseCalls.Task.WaitAsync(cancellationToken);
            Interlocked.Decrement(ref activeCalls);
            yield return new ChatResponseUpdate();
        }

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }

        public void ReleaseCalls() => releaseCalls.TrySetResult(true);
    }
}
