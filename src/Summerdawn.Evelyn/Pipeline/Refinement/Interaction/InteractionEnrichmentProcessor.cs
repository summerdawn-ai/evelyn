using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Calls the interaction enrichment agent and parses the structured result.
/// </summary>
internal sealed class InteractionEnrichmentProcessor(IAIAgentFactory factory, IServiceProvider services, InteractionPromptBuilder promptBuilder, ILogger<InteractionEnrichmentProcessor> logger) : IDisposable
{
    private readonly Lazy<Task<AIAgent>> conversationAgentLazy = new(() => factory.CreateAsync(AgentKeys.ConversationEnrichment, services));
    private Lazy<Task<AIAgent>>? eventAgentLazy;
    private bool disposed;

    /// <summary>
    /// Builds and enriches one interaction from its derived entity and raw source material.
    /// </summary>
    public async Task<InteractionEnrichmentResult> EnrichAsync(InteractionEntity interaction, InteractionRawContent rawContent, CancellationToken cancellationToken = default)
    {
        string enrichmentPrompt = promptBuilder.BuildEnrichmentPrompt(interaction, rawContent);
        return await RunAsync(interaction.Type, enrichmentPrompt, cancellationToken);
    }

    /// <summary>
    /// Runs the interaction enrichment agent against a pre-built prompt.
    /// </summary>
    public async Task<InteractionEnrichmentResult> RunAsync(InteractionType interactionType, string enrichmentPrompt, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var agent = await GetAgentAsync(interactionType, cancellationToken).WaitAsync(cancellationToken);
        var response = await agent.RunAsync(enrichmentPrompt, cancellationToken: cancellationToken);
        var result = InteractionResponseParser.TryParseEnrichmentResponse(response.Text ?? string.Empty);
        if (result is null)
        {
            string errorCodes = string.Join(", ", response.Messages.SelectMany(message => message.Contents).OfType<ErrorContent>()
                .Select(error => error.ErrorCode).Where(code => !string.IsNullOrWhiteSpace(code)).Distinct(StringComparer.Ordinal));

            logger.LogWarning("Failed to parse interaction enrichment payload with provider error codes {ProviderErrorCodes}.", errorCodes);
            throw new InvalidOperationException("Interaction enrichment returned an invalid payload.");
        }

        return result;
    }

    /// <summary>
    /// Disposes any created agent instance.
    /// </summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        DisposeAgent(conversationAgentLazy);
        DisposeAgent(eventAgentLazy);
    }

    /// <summary>
    /// Resolves the source-appropriate enrichment agent for an interaction type.
    /// </summary>
    private Task<AIAgent> GetAgentAsync(InteractionType interactionType, CancellationToken cancellationToken) =>
        interactionType == InteractionType.CalendarEvent
            // Event agents may discover MCP tools; cancel this work item's construction wait, not the shared connection.
            ? LazyInitializer.EnsureInitialized(ref eventAgentLazy,
                () => new Lazy<Task<AIAgent>>(() => factory.CreateAsync(AgentKeys.EventEnrichment, services, cancellationToken))).Value
            : conversationAgentLazy.Value;

    /// <summary>
    /// Disposes a lazily created agent only when construction completed successfully.
    /// </summary>
    private static void DisposeAgent(Lazy<Task<AIAgent>>? agentLazy)
    {
        if (agentLazy is { IsValueCreated: true } && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }
}
