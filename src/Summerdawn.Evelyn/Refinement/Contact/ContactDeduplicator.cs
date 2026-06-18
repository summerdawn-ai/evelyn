using System.Text.Json;

using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Calls the contact-deduplication agent and parses the structured result.
/// </summary>
public sealed class ContactDeduplicator(IAIAgentFactory factory, IServiceProvider services, ContactPromptBuilder promptBuilder, ILogger<ContactDeduplicator> logger)
    : IContactDeduplicator, IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.ContactDeduplication, services));
    private bool disposed;

    /// <inheritdoc />
    public async Task<ContactDeduplicationDecision> DeduplicateAsync(ContactDeduplicationContext context, CancellationToken cancellationToken = default)
    {
        string prompt = promptBuilder.BuildDeduplicationPrompt(context);
        var agent = await agentLazy.Value;
        var session = await agent.CreateSessionAsync(cancellationToken);
        string response = (await agent.RunAsync(prompt, session, options: null, cancellationToken)).Text ?? string.Empty;
        var result = TryParseDecision(response);
        if (result is null)
        {
            logger.LogWarning("Failed to parse contact deduplication payload for identity {IdentityId}.", context.CandidateIdentity.Id);
            throw new InvalidOperationException($"Contact deduplication returned an invalid payload for identity '{context.CandidateIdentity.Id}'.");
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
    /// Parses the agent response into the expected action-and-name result shape.
    /// </summary>
    private static ContactDeduplicationDecision? TryParseDecision(string response)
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
            string? actionValue = root.TryGetProperty("action", out var actionElement) && actionElement.ValueKind == JsonValueKind.String
                ? actionElement.GetString()?.Trim()
                : null;
            if (!TryParseAction(actionValue, out var action))
            {
                return null;
            }

            string? targetContactId = root.TryGetProperty("targetContactId", out var targetElement) && targetElement.ValueKind == JsonValueKind.String
                ? targetElement.GetString()?.Trim()
                : null;
            string? displayName = root.TryGetProperty("displayName", out var displayNameElement) && displayNameElement.ValueKind == JsonValueKind.String
                ? displayNameElement.GetString()?.Trim()
                : null;
            string? givenName = root.TryGetProperty("givenName", out var givenNameElement) && givenNameElement.ValueKind == JsonValueKind.String
                ? givenNameElement.GetString()?.Trim()
                : null;
            string? familyName = root.TryGetProperty("familyName", out var familyNameElement) && familyNameElement.ValueKind == JsonValueKind.String
                ? familyNameElement.GetString()?.Trim()
                : null;
            string? reason = root.TryGetProperty("reason", out var reasonElement) && reasonElement.ValueKind == JsonValueKind.String
                ? reasonElement.GetString()?.Trim()
                : null;

            return new ContactDeduplicationDecision(action, NormalizeNull(targetContactId), NormalizeNull(displayName), NormalizeNull(givenName),
                NormalizeNull(familyName), NormalizeNull(reason));
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Parses one action string from the agent payload.
    /// </summary>
    private static bool TryParseAction(string? value, out ContactDeduplicationAction action)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "attach":
                action = ContactDeduplicationAction.Attach;
                return true;
            case "promote":
                action = ContactDeduplicationAction.Promote;
                return true;
            case "delete":
                action = ContactDeduplicationAction.Delete;
                return true;
            default:
                action = default;
                return false;
        }
    }

    /// <summary>
    /// Converts blank strings into <see langword="null"/> so downstream code can treat them consistently.
    /// </summary>
    private static string? NormalizeNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value;
}
