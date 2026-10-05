using System.Text.Json;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Calls the interaction enrichment agent and parses the structured result.
/// </summary>
public sealed class InteractionEnrichmentProcessor(IAIAgentFactory factory, IServiceProvider services, InteractionPromptBuilder promptBuilder, ILogger<InteractionEnrichmentProcessor> logger) : IDisposable
{
    private readonly Lazy<Task<AIAgent>> conversationAgentLazy = new(() => factory.CreateAsync(AgentKeys.ConversationEnrichment, services));
    private readonly Lazy<Task<AIAgent>> eventAgentLazy = new(() => factory.CreateAsync(AgentKeys.EventEnrichment, services));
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
        var agent = await GetAgentAsync(interactionType);
        var response = await agent.RunAsync(enrichmentPrompt, cancellationToken: cancellationToken);
        var payload = TryParsePayload(response.Text);
        if (payload is null)
        {
            string errorCodes = string.Join(", ", response.Messages.SelectMany(message => message.Contents).OfType<ErrorContent>()
                .Select(error => error.ErrorCode).Where(code => !string.IsNullOrWhiteSpace(code)).Distinct(StringComparer.Ordinal));

            logger.LogWarning("Failed to parse interaction enrichment payload with provider error codes {ProviderErrorCodes}.", errorCodes);
            throw new InvalidOperationException("Interaction enrichment returned an invalid payload.");
        }

        return payload;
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
    /// Parses the enrichment agent response into summary, topic, and suggested-mention output.
    /// </summary>
    private static InteractionEnrichmentResult? TryParsePayload(string response)
    {
        string trimmed = response.Trim();
        if (trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            string[] chunks = trimmed.Split("```", StringSplitOptions.RemoveEmptyEntries);
            trimmed = chunks.Length == 0 ? trimmed : chunks[0];
            if (trimmed.StartsWith("json", StringComparison.OrdinalIgnoreCase))
            {
                trimmed = trimmed[4..].Trim();
            }
        }

        try
        {
            using var document = JsonDocument.Parse(trimmed);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? summary = root.TryGetProperty("summary", out var summaryElement) &&
                summaryElement.ValueKind == JsonValueKind.String
                ? summaryElement.GetString()?.Trim()
                : null;
            if (string.IsNullOrWhiteSpace(summary))
            {
                return null;
            }

            var topics = new List<string>();
            if (root.TryGetProperty("topics", out var topicsElement) && topicsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var topicElement in topicsElement.EnumerateArray())
                {
                    if (topicElement.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    string? topic = topicElement.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(topic) && !topics.Contains(topic, StringComparer.OrdinalIgnoreCase))
                    {
                        topics.Add(topic);
                    }
                }
            }

            var suggestedMentions = new List<SuggestedInteractionMention>();
            JsonElement suggestedMentionsElement;
            if ((root.TryGetProperty("suggested_mentions", out suggestedMentionsElement) || root.TryGetProperty("suggested_contacts", out suggestedMentionsElement)) &&
                suggestedMentionsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var mentionElement in suggestedMentionsElement.EnumerateArray())
                {
                    if (mentionElement.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    string? displayName = (mentionElement.TryGetProperty("display_name", out var displayNameElement) &&
                            displayNameElement.ValueKind == JsonValueKind.String
                            ? displayNameElement.GetString()?.Trim()
                            : null)
                        ?? (mentionElement.TryGetProperty("name", out var nameElement) &&
                        nameElement.ValueKind == JsonValueKind.String
                        ? nameElement.GetString()?.Trim()
                        : null);
                    string? evidence = mentionElement.TryGetProperty("evidence", out var evidenceElement) &&
                        evidenceElement.ValueKind == JsonValueKind.String
                        ? evidenceElement.GetString()?.Trim()
                        : null;
                    if (string.IsNullOrWhiteSpace(displayName) ||
                        suggestedMentions.Any(existing => string.Equals(existing.DisplayName, displayName, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    suggestedMentions.Add(new SuggestedInteractionMention(displayName, evidence));
                }
            }

            return new InteractionEnrichmentResult(summary, topics, suggestedMentions);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Resolves the source-appropriate enrichment agent for an interaction type.
    /// </summary>
    private Task<AIAgent> GetAgentAsync(InteractionType interactionType) =>
        interactionType == InteractionType.CalendarEvent
            ? eventAgentLazy.Value
            : conversationAgentLazy.Value;

    /// <summary>
    /// Disposes a lazily created agent only when construction completed successfully.
    /// </summary>
    private static void DisposeAgent(Lazy<Task<AIAgent>> agentLazy)
    {
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }
}
