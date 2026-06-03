using System.Text.Json;

using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Calls the contact-enrichment agent and parses the structured result.
/// </summary>
public sealed class ContactEnricher(
    IAIAgentFactory factory,
    IServiceProvider services,
    ContactPromptBuilder promptBuilder,
    ILogger<ContactEnricher> logger) : IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.ContactEnrichment, services));
    private bool disposed;

    /// <summary>
    /// Builds and enriches one contact from its derived source context.
    /// </summary>
    public async Task<ContactEnricherResult> EnrichAsync(
        ContactEnrichmentContext context,
        CancellationToken cancellationToken = default)
    {
        string enrichmentPrompt = promptBuilder.BuildEnrichmentPrompt(context);
        return await RunAsync(enrichmentPrompt, cancellationToken);
    }

    /// <summary>
    /// Runs the contact enrichment agent against a pre-built prompt.
    /// </summary>
    public async Task<ContactEnricherResult> RunAsync(
        string enrichmentPrompt,
        CancellationToken cancellationToken = default)
    {
        var agent = await agentLazy.Value;
        var session = await agent.CreateSessionAsync(cancellationToken);
        string response = (await agent.RunAsync(enrichmentPrompt, session, options: null, cancellationToken)).Text ?? string.Empty;
        var result = TryParseResult(response);
        if (result is null)
        {
            logger.LogWarning("Failed to parse contact enrichment payload.");
            return new ContactEnricherResult(null, []);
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
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }

    /// <summary>
    /// Parses the agent response into the expected summary-and-topics result shape.
    /// </summary>
    private static ContactEnricherResult? TryParseResult(string response)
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

            return new ContactEnricherResult(
                string.IsNullOrWhiteSpace(summary) ? null : summary,
                topics);
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
