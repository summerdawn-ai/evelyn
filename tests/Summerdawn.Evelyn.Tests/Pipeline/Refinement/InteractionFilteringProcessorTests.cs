using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Pipeline.Refinement;
using Summerdawn.Evelyn.Tests.Agents;

namespace Summerdawn.Evelyn.Tests.Pipeline.Refinement;

public sealed class InteractionFilteringProcessorTests
{
    [Theory]
    [InlineData("")]
    [InlineData("not json")]
    [InlineData("null")]
    [InlineData("[]")]
    [InlineData("{}")]
    [InlineData("{\"is_private\":null,\"is_important\":null}")]
    [InlineData("{\"is_private\":\"false\",\"is_important\":\"true\"}")]
    public async Task FilterAsync_WhenPayloadIsInvalid_ThrowsWithoutContinuing(string response)
    {
        var invalidAgent = CreateAgent(response);
        var importanceAgent = CreateAgent("{\"is_important\":true}");
        using var privacyProcessor = CreateProcessor(invalidAgent, importanceAgent);
        var interaction = new InteractionEntity
        {
            Id = "interaction-1",
            Type = InteractionType.LinkedInConversation,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.LinkedInConversation,
            SourceReference = "source",
        };
        var rawContent = new LinkedInInteractionRawContent([], null!);

        await Assert.ThrowsAsync<InvalidOperationException>(() => privacyProcessor.FilterAsync(interaction, rawContent, interaction.Type));

        Assert.Equal(0, importanceAgent.NormalCalls);

        using var importanceProcessor = CreateProcessor(CreateAgent("{\"is_private\":false}"), invalidAgent);

        await Assert.ThrowsAsync<InvalidOperationException>(() => importanceProcessor.FilterAsync(interaction, rawContent, interaction.Type));
    }

    [Theory]
    [InlineData(true, true, true, false)]
    [InlineData(false, false, false, true)]
    [InlineData(false, true, false, false)]
    public async Task FilterAsync_WhenPayloadIsValid_PreservesFiltering(bool isPrivate, bool isImportant, bool expectedPrivate, bool expectedIrrelevant)
    {
        var privacyAgent = CreateAgent($"{{\"is_private\":{isPrivate.ToString().ToLowerInvariant()},\"reason\":\"privacy\"}}");
        var importanceAgent = CreateAgent($"{{\"is_important\":{isImportant.ToString().ToLowerInvariant()},\"reason\":\"importance\"}}");
        using var processor = CreateProcessor(privacyAgent, importanceAgent);
        var interaction = new InteractionEntity
        {
            Id = "interaction-1",
            Type = InteractionType.LinkedInConversation,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.LinkedInConversation,
            SourceReference = "source",
        };

        var result = await processor.FilterAsync(interaction, new LinkedInInteractionRawContent([], null!), interaction.Type);

        Assert.Equal(expectedPrivate, result.IsPrivate);
        Assert.Equal(expectedIrrelevant, result.IsIrrelevant);
        Assert.Equal(isPrivate ? "privacy" : "importance", result.Reason);
        Assert.Equal(isPrivate ? 0 : 1, importanceAgent.NormalCalls);
    }

    private static MiddlewareRecordingAgent CreateAgent(string response) =>
        new() { Response = new AgentResponse(new ChatMessage(ChatRole.Assistant, response)) };

    private static InteractionFilteringProcessor CreateProcessor(AIAgent privacyAgent, AIAgent importanceAgent) =>
        new(new StubAgentFactory(privacyAgent, importanceAgent), null!, new(new(), new(), new()), NullLogger<InteractionFilteringProcessor>.Instance);

    private sealed class StubAgentFactory(AIAgent privacyAgent, AIAgent importanceAgent) : IAIAgentFactory
    {
        public Task<AIAgent> CreateAsync(string key, IServiceProvider scopedServices, CancellationToken cancellationToken = default) =>
            Task.FromResult(key == AgentKeys.PrivacyFilter ? privacyAgent : importanceAgent);
    }
}
