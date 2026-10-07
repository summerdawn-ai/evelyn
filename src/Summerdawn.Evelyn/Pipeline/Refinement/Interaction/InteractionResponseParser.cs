using System.Text.Json;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Parses structured JSON responses from interaction refinement agents.
/// </summary>
internal static class InteractionResponseParser
{
    /// <summary>
    /// Parses an interaction-enrichment response into summary, topic, and suggested-mention output.
    /// </summary>
    public static InteractionEnrichmentResult? TryParseEnrichmentResponse(string response)
    {
        if (!TryParseRoot(response, out var root))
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

    /// <summary>
    /// Parses a privacy-filter response into its classification and optional reason.
    /// </summary>
    public static PrivacyFilterResponse? TryParsePrivacyFilterResponse(string response)
    {
        if (!TryParseRoot(response, out var root) ||
            !root.TryGetProperty("is_private", out var value) ||
            value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        string? reason = root.TryGetProperty("reason", out var reasonValue) && reasonValue.ValueKind == JsonValueKind.String
            ? reasonValue.GetString()?.Trim()
            : null;
        return new PrivacyFilterResponse(value.GetBoolean(), reason);
    }

    /// <summary>
    /// Parses an importance-filter response into its classification and optional reason.
    /// </summary>
    public static ImportanceFilterResponse? TryParseImportanceFilterResponse(string response)
    {
        if (!TryParseRoot(response, out var root) ||
            !root.TryGetProperty("is_important", out var value) ||
            value.ValueKind is not (JsonValueKind.True or JsonValueKind.False))
        {
            return null;
        }

        string? reason = root.TryGetProperty("reason", out var reasonValue) && reasonValue.ValueKind == JsonValueKind.String
            ? reasonValue.GetString()?.Trim()
            : null;
        return new ImportanceFilterResponse(value.GetBoolean(), reason);
    }

    private static bool TryParseRoot(string response, out JsonElement root)
    {
        root = default;
        string trimmed = StripCodeFence(response);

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

    private static string StripCodeFence(string response)
    {
        string trimmed = response.Trim();
        if (!trimmed.StartsWith("```", StringComparison.Ordinal))
        {
            return trimmed;
        }

        string[] chunks = trimmed.Split("```", StringSplitOptions.RemoveEmptyEntries);
        trimmed = chunks.Length == 0 ? trimmed : chunks[0];
        return trimmed.StartsWith("json", StringComparison.OrdinalIgnoreCase) ? trimmed[4..].Trim() : trimmed;
    }

    internal sealed record PrivacyFilterResponse(bool IsPrivate, string? Reason);

    internal sealed record ImportanceFilterResponse(bool IsImportant, string? Reason);
}
