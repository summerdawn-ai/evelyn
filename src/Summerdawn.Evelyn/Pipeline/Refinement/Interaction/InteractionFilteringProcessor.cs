using System.Text.Json;

using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Runs the privacy gate first and, when the interaction survives, the source-appropriate importance gate for a single interaction.
/// </summary>
public sealed class InteractionFilteringProcessor(IAIAgentFactory factory, IServiceProvider services, InteractionPromptBuilder promptBuilder, ILogger<InteractionFilteringProcessor> logger) : IDisposable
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
        string privacyResponse = (await privacyAgent.RunAsync(filterPrompt, cancellationToken: cancellationToken)).Text ?? string.Empty;
        var privacyPayload = TryParsePrivacyPayload(privacyResponse);
        if (privacyPayload is null)
        {
            logger.LogWarning("Failed to parse privacy payload for interaction type {InteractionType}.", interactionType);
            throw new InvalidOperationException("Interaction privacy filtering returned an invalid payload.");
        }

        if (privacyPayload.IsPrivate)
        {
            return new InteractionFilteringResult(true, false, privacyPayload.Reason);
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
        string importanceResponse = (await importanceAgent.RunAsync(filterPrompt, cancellationToken: cancellationToken)).Text ?? string.Empty;
        var importancePayload = TryParseImportancePayload(importanceResponse);
        if (importancePayload is null)
        {
            logger.LogWarning("Failed to parse importance payload for interaction type {InteractionType}.", interactionType);
            throw new InvalidOperationException("Interaction importance filtering returned an invalid payload.");
        }

        if (!importancePayload.IsImportant)
        {
            return new InteractionFilteringResult(false, true, importancePayload.Reason);
        }

        // Include (most recent) reason why interaction was _not_ filtered in result.
        return new InteractionFilteringResult(false, false, importancePayload.Reason);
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
    /// Parses the privacy agent JSON payload into the minimal filter result shape.
    /// </summary>
    private static FilterPrivacyPayload? TryParsePrivacyPayload(string response)
    {
        if (!TryParseRoot(response, out var root))
        {
            return null;
        }

        if (!root.TryGetProperty("is_private", out var value) || value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        bool isPrivate = value.GetBoolean();
        string? reason = root.TryGetProperty("reason", out var reasonValue) && reasonValue.ValueKind == JsonValueKind.String
            ? reasonValue.GetString()?.Trim()
            : null;
        return new FilterPrivacyPayload(isPrivate, reason);
    }

    /// <summary>
    /// Parses the importance agent JSON payload into the minimal filter result shape.
    /// </summary>
    private static FilterImportancePayload? TryParseImportancePayload(string response)
    {
        if (!TryParseRoot(response, out var root))
        {
            return null;
        }

        if (!root.TryGetProperty("is_important", out var value) || value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        bool isImportant = value.GetBoolean();
        string? reason = root.TryGetProperty("reason", out var reasonValue) && reasonValue.ValueKind == JsonValueKind.String
            ? reasonValue.GetString()?.Trim()
            : null;
        return new FilterImportancePayload(isImportant, reason);
    }

    /// <summary>
    /// Extracts a JSON root object from a raw agent response, including fenced-code responses.
    /// </summary>
    private static bool TryParseRoot(string response, out JsonElement root)
    {
        root = default;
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
            root = document.RootElement.Clone();
            return root.ValueKind == JsonValueKind.Object;
        }
        catch (JsonException)
        {
            return false;
        }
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

    private sealed record FilterPrivacyPayload(bool IsPrivate, string? Reason);

    private sealed record FilterImportancePayload(bool IsImportant, string? Reason);
}
