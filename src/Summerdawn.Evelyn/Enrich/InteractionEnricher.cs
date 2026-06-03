using System.Text.Json;

using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Calls the interaction enrichment agent and parses the structured result.
/// </summary>
public sealed class InteractionEnricher(
    IAIAgentFactory factory,
    IServiceProvider services,
    ILogger<InteractionEnricher> logger) : IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.InteractionEnrichment, services));
    private bool disposed;

    /// <summary>
    /// Enriches a single interaction prompt with summary, topics, and suggested contacts.
    /// </summary>
    /// <param name="enrichmentPrompt">The full prompt to send to the agent.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>The parsed enrichment output.</returns>
    public async Task<InteractionEnrichmentOutput> EnrichAsync(
        string enrichmentPrompt,
        CancellationToken cancellationToken = default)
    {
        var agent = await agentLazy.Value;
        var session = await agent.CreateSessionAsync(cancellationToken);
        string response = (await agent.RunAsync(enrichmentPrompt, session, options: null, cancellationToken)).Text ?? string.Empty;
        var payload = TryParsePayload(response);
        if (payload is null)
        {
            logger.LogWarning("Failed to parse interaction enrichment payload.");
            return new InteractionEnrichmentOutput(null, [], []);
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
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }

    /// <summary>
    /// Parses the enrichment agent response into summary, topic, and suggested-contact output.
    /// </summary>
    private static InteractionEnrichmentOutput? TryParsePayload(string response)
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

            string? summary = root.TryGetProperty("summary", out var summaryElement) &&
                summaryElement.ValueKind == JsonValueKind.String
                ? summaryElement.GetString()?.Trim()
                : null;

            var topics = new List<string>();
            if (root.TryGetProperty("topics", out var topicsElement) &&
                topicsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var topicElement in topicsElement.EnumerateArray())
                {
                    if (topicElement.ValueKind != JsonValueKind.String)
                    {
                        continue;
                    }

                    string? topic = topicElement.GetString()?.Trim();
                    if (!string.IsNullOrWhiteSpace(topic) &&
                        !topics.Contains(topic, StringComparer.OrdinalIgnoreCase))
                    {
                        topics.Add(topic);
                    }
                }
            }

            var suggestedContacts = new List<SuggestedContact>();
            if (root.TryGetProperty("suggested_contacts", out var suggestedContactsElement) &&
                suggestedContactsElement.ValueKind == JsonValueKind.Array)
            {
                foreach (var contactElement in suggestedContactsElement.EnumerateArray())
                {
                    if (contactElement.ValueKind != JsonValueKind.Object)
                    {
                        continue;
                    }

                    string? name = contactElement.TryGetProperty("name", out var nameElement) &&
                        nameElement.ValueKind == JsonValueKind.String
                        ? nameElement.GetString()?.Trim()
                        : null;
                    string? evidence = contactElement.TryGetProperty("evidence", out var evidenceElement) &&
                        evidenceElement.ValueKind == JsonValueKind.String
                        ? evidenceElement.GetString()?.Trim()
                        : null;
                    if (string.IsNullOrWhiteSpace(name) ||
                        suggestedContacts.Any(existing => string.Equals(existing.Name, name, StringComparison.OrdinalIgnoreCase)))
                    {
                        continue;
                    }

                    suggestedContacts.Add(new SuggestedContact(name, evidence));
                }
            }

            return new InteractionEnrichmentOutput(
                string.IsNullOrWhiteSpace(summary) ? null : summary,
                topics,
                suggestedContacts);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
