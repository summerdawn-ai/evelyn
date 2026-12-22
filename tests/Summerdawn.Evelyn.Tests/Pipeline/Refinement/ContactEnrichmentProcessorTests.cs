using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Pipeline.Refinement;
using Summerdawn.Evelyn.Tests.Agents;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class ContactEnrichmentProcessorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    public async Task RunAsync_WhenPayloadIsInvalid_Throws(string response)
    {
        using var processor = CreateProcessor(response);

        await Assert.ThrowsAsync<InvalidOperationException>(() => processor.RunAsync("Synthetic enrichment prompt"));
    }

    [Fact]
    public async Task RunAsync_WhenValidPayloadHasNullSummary_ReturnsDesiredState()
    {
        using var processor = CreateProcessor("{\"contact\":{\"displayName\":\"Alice Example\"},\"summary\":null,\"attributes\":[],\"notes\":[]}");

        var result = await processor.RunAsync("Synthetic enrichment prompt");

        Assert.Equal("Alice Example", result.Contact.DisplayName);
        Assert.Null(result.Summary);
        Assert.Empty(result.Attributes);
        Assert.Empty(result.Notes);
    }

    [Fact]
    public async Task RunAsync_CancellationDuringAgentCreationCancelsDiscoveryWait()
    {
        var factory = new PendingAgentFactory();
        var builder = new ContactPromptBuilder(Options.Create(new ContactPromptBuilderOptions()));
        using var processor = new ContactEnrichmentProcessor(factory, null!, builder, NullLogger<ContactEnrichmentProcessor>.Instance);
        using var cancellation = new CancellationTokenSource();
        var operation = processor.RunAsync("Synthetic enrichment prompt", cancellation.Token);
        try
        {
            cancellation.Cancel();
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => operation.WaitAsync(TimeSpan.FromSeconds(2)));
            Assert.Equal(cancellation.Token, factory.CreationToken);
        }
        finally
        {
            factory.Creation.TrySetCanceled();
        }
    }

    private static ContactEnrichmentProcessor CreateProcessor(string response) =>
        new(new StubAgentFactory(new MiddlewareRecordingAgent { Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, response)) }),
            null!, new(Options.Create(new ContactPromptBuilderOptions())), NullLogger<ContactEnrichmentProcessor>.Instance);

    private sealed class PendingAgentFactory : IAIAgentFactory
    {
        public TaskCompletionSource<AIAgent> Creation { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public CancellationToken CreationToken { get; private set; }

        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default)
        {
            CreationToken = cancellationToken;
            return Creation.Task.WaitAsync(cancellationToken);
        }
    }

    private sealed class StubAgentFactory(AIAgent agent) : IAIAgentFactory
    {
        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default) =>
            Task.FromResult(agent);
    }
}
