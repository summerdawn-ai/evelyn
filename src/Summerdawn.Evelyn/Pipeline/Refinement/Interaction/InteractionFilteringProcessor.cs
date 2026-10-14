using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Runs the privacy gate first and, when the interaction survives, the source-appropriate importance gate for a single interaction.
/// </summary>
internal sealed class InteractionFilteringProcessor(IAIAgentFactory factory, IServiceProvider services, InteractionPromptBuilder promptBuilder, ILogger<InteractionFilteringProcessor> logger) : IDisposable
{
    private readonly Lazy<Task<AIAgent>> privacyAgentLazy = new(() => factory.CreateAsync(AgentKeys.PrivacyFilter, services));
    private readonly Lazy<Task<AIAgent>> conversationImportanceAgentLazy = new(() => factory.CreateAsync(AgentKeys.ConversationImportanceFilter, services));
    private readonly Lazy<Task<AIAgent>> eventImportanceAgentLazy = new(() => factory.CreateAsync(AgentKeys.EventImportanceFilter, services));
    private bool disposed;

    /// <summary>
    /// Evaluates whether an interaction should be hidden for privacy, marked irrelevant, or allowed to continue to enrichment.
    /// </summary>
    /// <param name="interaction">The derived interaction being processed.</param>
    /// <param name="rawContent">The raw source material loaded for the interaction.</param>
    /// <param name="interactionType">The derived interaction type.</param>
    /// <param name="cancellationToken">Cancels interaction filtering.</param>
    /// <returns>The privacy and importance outcome for the interaction.</returns>
    public async Task<InteractionFilteringResult> FilterAsync(InteractionEntity interaction, InteractionRawContent rawContent, InteractionType interactionType, CancellationToken cancellationToken = default)
    {
        // Run privacy first because private interactions should never continue to importance or enrichment.
        string filterPrompt = promptBuilder.BuildFilterPrompt(interaction, rawContent);
        var privacyAgent = await privacyAgentLazy.Value;
        var privacyResponse = await privacyAgent.RunAsync(filterPrompt, cancellationToken: cancellationToken);
        var privacyResult = InteractionResponseParser.TryParsePrivacyFilterResponse(privacyResponse.Text ?? string.Empty);
        if (privacyResult is null)
        {
            logger.LogWarning("Failed to parse privacy payload for interaction type {InteractionType}.", interactionType);
            throw new InvalidOperationException("Interaction privacy filtering returned an invalid payload.");
        }

        if (privacyResult.IsPrivate)
        {
            return new InteractionFilteringResult(true, false, privacyResult.Reason);
        }

        // Reuse the conversation importance filter for both email and LinkedIn conversations.
        string? importanceKey = interactionType switch
        {
            InteractionType.EmailConversation => AgentKeys.ConversationImportanceFilter,
            InteractionType.LinkedInConversation => AgentKeys.ConversationImportanceFilter,
            InteractionType.CalendarEvent => AgentKeys.EventImportanceFilter,
            _ => null,
        };

        if (importanceKey is null)
        {
            return new InteractionFilteringResult(false, false, null);
        }

        var importanceAgent = importanceKey == AgentKeys.EventImportanceFilter
            ? await eventImportanceAgentLazy.Value
            : await conversationImportanceAgentLazy.Value;
        var importanceResponse = await importanceAgent.RunAsync(filterPrompt, cancellationToken: cancellationToken);
        var importanceResult = InteractionResponseParser.TryParseImportanceFilterResponse(importanceResponse.Text ?? string.Empty);
        if (importanceResult is null)
        {
            logger.LogWarning("Failed to parse importance payload for interaction type {InteractionType}.", interactionType);
            throw new InvalidOperationException("Interaction importance filtering returned an invalid payload.");
        }

        if (!importanceResult.IsImportant)
        {
            return new InteractionFilteringResult(false, true, importanceResult.Reason);
        }

        // Include (most recent) reason why interaction was _not_ filtered in result.
        return new InteractionFilteringResult(false, false, importanceResult.Reason);
    }

    /// <summary>
    /// Disposes any created agent instances.
    /// </summary>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }

        disposed = true;
        DisposeAgent(privacyAgentLazy);
        DisposeAgent(conversationImportanceAgentLazy);
        DisposeAgent(eventImportanceAgentLazy);
    }

    /// <summary>
    /// Disposes a lazily created agent only when its construction has completed successfully.
    /// </summary>
    private static void DisposeAgent(Lazy<Task<AIAgent>> agentLazy)
    {
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }

}
