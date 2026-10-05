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

    private static ContactEnrichmentProcessor CreateProcessor(string response) =>
        new(new StubAgentFactory(new MiddlewareRecordingAgent { Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, response)) }),
            null!, new(), NullLogger<ContactEnrichmentProcessor>.Instance);

    private sealed class StubAgentFactory(AIAgent agent) : IAIAgentFactory
    {
        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default) =>
            Task.FromResult(agent);
    }
}
