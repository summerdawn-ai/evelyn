using System.ClientModel;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Refinement;
using Summerdawn.Evelyn.Tests.Agents;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class InteractionEnrichmentProcessorTests
{
    [Theory]
    [InlineData("{}")]
    [InlineData("{\"summary\":null}")]
    [InlineData("{\"summary\":\"  \"}")]
    [InlineData("")]
    [InlineData("not json")]
    public async Task RunAsync_WhenResponseIsInvalidOrMissingSummary_ReturnsResultWithNullSummary(string response)
    {
        var agent = new MiddlewareRecordingAgent { Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, response)) };
        using var processor = CreateProcessor(agent);

        var result = await processor.RunAsync(InteractionType.EmailConversation, "Synthetic enrichment prompt");

        Assert.NotNull(result);
        Assert.Null(result.Summary);
        Assert.Empty(result.Topics);
        Assert.Empty(result.SuggestedMentions);
        Assert.Equal(1, agent.NormalCalls);
        Assert.Equal(0, agent.StreamingCalls);
    }

    [Fact]
    public async Task RunAsync_WhenResponseIsFencedJson_ReturnsEnrichment()
    {
        var agent = new MiddlewareRecordingAgent
        {
            Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, "```json\n{\"summary\":\"  Project update  \",\"topics\":[\"planning\"]}\n```")),
        };
        using var processor = CreateProcessor(agent);

        var result = await processor.RunAsync(InteractionType.EmailConversation, "Synthetic enrichment prompt");

        Assert.NotNull(result);
        Assert.Equal("Project update", result.Summary);
        Assert.Equal(["planning"], result.Topics);
    }

    [Fact]
    public async Task RunAsync_WhenResponseContainsOnlyProviderError_ReturnsResultWithNullSummary()
    {
        var agent = new MiddlewareRecordingAgent
        {
            Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, [new ErrorContent("Provider failure") { ErrorCode = "rate_limit_exceeded" }])),
        };
        using var processor = CreateProcessor(agent);

        var result = await processor.RunAsync(InteractionType.EmailConversation, "Synthetic enrichment prompt");

        Assert.NotNull(result);
        Assert.Null(result.Summary);
        Assert.Empty(result.Topics);
        Assert.Empty(result.SuggestedMentions);
    }

    [Fact]
    public async Task RunAsync_WhenProviderThrows_PreservesOriginalException()
    {
        var expected = new ClientResultException("HTTP 429 provider failure");
        using var processor = CreateProcessor(new MiddlewareRecordingAgent { NormalException = expected });

        var exception = await Assert.ThrowsAsync<ClientResultException>(() => processor.RunAsync(InteractionType.EmailConversation, "Synthetic enrichment prompt"));

        Assert.Same(expected, exception);
    }

    private static InteractionEnrichmentProcessor CreateProcessor(AIAgent agent) =>
        new(new StubAgentFactory(agent), null!, new(new(), new(), new()), NullLogger<InteractionEnrichmentProcessor>.Instance);

    private sealed class StubAgentFactory(AIAgent agent) : IAIAgentFactory
    {
        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default) =>
            Task.FromResult(agent);
    }
}
