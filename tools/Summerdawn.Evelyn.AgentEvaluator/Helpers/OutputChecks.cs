using System.Text.Json;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Pipeline.Refinement;

namespace Summerdawn.Evelyn.AgentEvaluator;

internal static class OutputChecks
{
    public static bool CanParse(string agent, string text) => !string.IsNullOrWhiteSpace(text) && agent switch
    {
        AgentKeys.Assistant or AgentKeys.Federation => true,
        AgentKeys.PrivacyFilter => InteractionResponseParser.TryParsePrivacyFilterResponse(text) is not null,
        AgentKeys.ConversationImportanceFilter or AgentKeys.EventImportanceFilter =>
            InteractionResponseParser.TryParseImportanceFilterResponse(text) is not null,
        AgentKeys.ConversationEnrichment or AgentKeys.EventEnrichment => InteractionResponseParser.TryParseEnrichmentResponse(text) is not null,
        AgentKeys.ContactEnrichment => ContactResponseParser.TryParseEnrichmentResponse(text) is not null,
        AgentKeys.ContactDeduplication => ContactResponseParser.TryParseDeduplicationResponse(text) is not null,
        AgentKeys.ContactAttribution => ContactResponseParser.TryParseAttributionResponse(text) is not null,
        AgentKeys.ContactRollup => ContactResponseParser.TryParseRollupResponse(text) is not null,
        _ => throw new ArgumentException($"Unsupported agent '{agent}'.")
    };

    /// <summary>Matches a partial JSON object recursively. Missing and explicit null are different outcomes.</summary>
    public static IEnumerable<string> Mismatches(JsonElement expected, JsonElement actual, string path = "$")
    {
        // Only objects support partial matches. Arrays must match in full, including order.
        if (expected.ValueKind != JsonValueKind.Object || actual.ValueKind != JsonValueKind.Object)
        {
            if (!JsonElement.DeepEquals(expected, actual))
            {
                yield return path;
            }
            yield break;
        }

        foreach (var property in expected.EnumerateObject())
        {
            string field = $"{path}.{property.Name}";
            if (!actual.TryGetProperty(property.Name, out var value))
            {
                yield return field;
                continue;
            }

            foreach (string difference in Mismatches(property.Value, value, field))
            {
                yield return difference;
            }
        }
    }
}
