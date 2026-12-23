using System.Text.Json;

using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Parses the structured JSON returned by contact refinement agents.
/// </summary>
internal static class ContactResponseParser
{
    /// <summary>
    /// Parses a raw contact-enrichment response into the expected desired-state contract.
    /// </summary>
    public static ContactEnrichmentResult? TryParseEnrichmentResponse(string response)
    {
        string trimmed = StripCodeFence(response);

        try
        {
            using var document = JsonDocument.Parse(trimmed);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            var contact = ParseContact(root);
            string? summary = ReadOptionalString(root, "summary");
            var attributes = ParseAttributes(root);
            var notes = ParseNotes(root);

            if (attributes.Count == 0 && root.TryGetProperty("topics", out var topicsElement))
            {
                attributes = ParseLegacyTopics(topicsElement);
            }

            return new ContactEnrichmentResult(contact, NormalizeNull(summary), attributes, notes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Parses the complete relationship assessment and rollup attributes.
    /// </summary>
    public static ContactRollupResult? TryParseRollupResponse(string response)
    {
        try
        {
            using var document = JsonDocument.Parse(StripCodeFence(response));
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object ||
                NormalizeNull(ReadOptionalString(root, "history")) is not { } history ||
                !TryParseEnum(root, "relationship", out ContactRelationship relationship) || !Enum.IsDefined(relationship) ||
                !TryParseEnum(root, "relationshipStrength", out RelationshipStrength strength) || !Enum.IsDefined(strength) ||
                !root.TryGetProperty("attributes", out var items) || items.ValueKind != JsonValueKind.Array)
            {
                return null;
            }

            // If parsing skipped an invalid or duplicate attribute, saving the remaining list could erase a valid attribute.
            var attributes = ParseAttributes(root);
            if (attributes.Count != items.GetArrayLength() ||
                attributes.Any(item => !Enum.IsDefined(item.Type) || !Enum.IsDefined(item.Stability)) ||
                items.EnumerateArray().Any(item => !item.TryGetProperty("relation", out var relation) ||
                    relation.ValueKind is not (JsonValueKind.String or JsonValueKind.Null)))
            {
                return null;
            }

            return new ContactRollupResult(history, relationship, strength, attributes);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a raw contact-attribution response into the expected decision contract.
    /// </summary>
    public static ContactAttributionDecision? TryParseAttributionResponse(string response)
    {
        string trimmed = StripCodeFence(response);

        try
        {
            using var document = JsonDocument.Parse(trimmed);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? interactionId = NormalizeNull(ReadOptionalString(root, "interactionId"));
            double? confidence = ReadOptionalDouble(root, "confidence");
            string? evidence = NormalizeNull(ReadOptionalString(root, "evidence"));

            if (interactionId is null)
            {
                return new ContactAttributionDecision(null, null, null);
            }

            return new ContactAttributionDecision(interactionId, confidence, evidence);
        }
        catch (JsonException)
        {
            return null;
        }
    }

    /// <summary>
    /// Parses a raw contact-deduplication response into the expected action-and-target-id contract.
    /// </summary>
    public static ContactDeduplicationDecision? TryParseDeduplicationResponse(string response)
    {
        string trimmed = StripCodeFence(response);

        try
        {
            using var document = JsonDocument.Parse(trimmed);
            var root = document.RootElement;
            if (root.ValueKind != JsonValueKind.Object)
            {
                return null;
            }

            string? actionValue = ReadOptionalString(root, "action");
            if (!TryParseDeduplicationAction(actionValue, out var action))
            {
                return null;
            }

            string? targetContactId = NormalizeNull(ReadOptionalString(root, "targetContactId"));
            string? reason = NormalizeNull(ReadOptionalString(root, "reason"));
            return new ContactDeduplicationDecision(action, targetContactId, reason);
        }
        catch (JsonException)
        {
            return null;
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

    private static ContactEnrichmentContactDetails ParseContact(JsonElement root)
    {
        if (!root.TryGetProperty("contact", out var contactElement) || contactElement.ValueKind != JsonValueKind.Object)
        {
            return new ContactEnrichmentContactDetails(null, null, null, null, null);
        }

        return new ContactEnrichmentContactDetails(
            NormalizeNull(ReadOptionalString(contactElement, "displayName")),
            NormalizeNull(ReadOptionalString(contactElement, "givenName")),
            NormalizeNull(ReadOptionalString(contactElement, "familyName")),
            NormalizeNull(ReadOptionalString(contactElement, "primaryCompany")),
            NormalizeNull(ReadOptionalString(contactElement, "primaryTitle")));
    }

    private static List<ContactEnrichmentAttribute> ParseAttributes(JsonElement root)
    {
        if (!root.TryGetProperty("attributes", out var attributesElement) || attributesElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var attributes = new List<ContactEnrichmentAttribute>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var attributeElement in attributesElement.EnumerateArray())
        {
            if (attributeElement.ValueKind != JsonValueKind.Object ||
                !TryParseEnum(attributeElement, "type", out AttributeType type) ||
                !TryParseEnum(attributeElement, "stability", out AttributeStability stability))
            {
                continue;
            }

            string? value = NormalizeNull(ReadOptionalString(attributeElement, "value"));
            if (value is null)
            {
                continue;
            }

            string? relation = NormalizeNull(ReadOptionalString(attributeElement, "relation"));
            string key = ContactAttributeSynchronizer.Key(type, relation, value);
            if (!seen.Add(key))
            {
                continue;
            }

            attributes.Add(new ContactEnrichmentAttribute(type, value, relation, stability)
            {
                Evidence = NormalizeNull(ReadOptionalString(attributeElement, "evidence")),
                Confidence = ReadConfidence(attributeElement),
            });
        }

        return attributes;
    }

    private static List<ContactEnrichmentAttribute> ParseLegacyTopics(JsonElement topicsElement)
    {
        if (topicsElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var attributes = new List<ContactEnrichmentAttribute>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var topicElement in topicsElement.EnumerateArray())
        {
            if (topicElement.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            string? topic = NormalizeNull(topicElement.GetString());
            if (topic is null || !seen.Add(ContactAttributeSynchronizer.Key(AttributeType.Topic, "about", topic)))
            {
                continue;
            }

            attributes.Add(new ContactEnrichmentAttribute(AttributeType.Topic, topic, "about", AttributeStability.Durable));
        }

        return attributes;
    }

    private static List<ContactEnrichmentNote> ParseNotes(JsonElement root)
    {
        if (!root.TryGetProperty("notes", out var notesElement) || notesElement.ValueKind != JsonValueKind.Array)
        {
            return [];
        }

        var notes = new List<ContactEnrichmentNote>();
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var noteElement in notesElement.EnumerateArray())
        {
            if (noteElement.ValueKind != JsonValueKind.Object || !TryParseEnum(noteElement, "type", out NoteType type))
            {
                continue;
            }

            string? text = NormalizeNull(ReadOptionalString(noteElement, "text"));
            if (text is null)
            {
                continue;
            }

            string key = BuildNoteKey(type, text);
            if (!seen.Add(key))
            {
                continue;
            }

            notes.Add(new ContactEnrichmentNote(type, text)
            {
                Evidence = NormalizeNull(ReadOptionalString(noteElement, "evidence")),
                Confidence = ReadConfidence(noteElement),
            });
        }

        return notes;
    }

    private static bool TryParseEnum<T>(JsonElement element, string propertyName, out T value) where T : struct, Enum
    {
        value = default;
        string? raw = ReadOptionalString(element, propertyName);
        return raw is not null && Enum.TryParse<T>(raw, ignoreCase: true, out value);
    }

    private static string? ReadOptionalString(JsonElement element, string propertyName) =>
        element.TryGetProperty(propertyName, out var propertyElement) && propertyElement.ValueKind == JsonValueKind.String
            ? propertyElement.GetString()?.Trim()
            : null;

    private static double? ReadConfidence(JsonElement element) =>
        element.TryGetProperty("confidence", out var score) && score.ValueKind == JsonValueKind.Number &&
        score.TryGetDouble(out double value) && value is >= 0 and <= 1 ? value : null;

    private static double? ReadOptionalDouble(JsonElement element, string propertyName)
    {
        if (!element.TryGetProperty(propertyName, out var propertyElement))
        {
            return null;
        }

        if (propertyElement.ValueKind == JsonValueKind.Number && propertyElement.TryGetDouble(out double numericValue))
        {
            return numericValue;
        }

        if (propertyElement.ValueKind == JsonValueKind.String &&
            double.TryParse(propertyElement.GetString(), out double parsedValue))
        {
            return parsedValue;
        }

        return null;
    }

    private static string? NormalizeNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static bool TryParseDeduplicationAction(string? value, out ContactDeduplicationAction action)
    {
        switch (value?.Trim().ToLowerInvariant())
        {
            case "attach":
                action = ContactDeduplicationAction.Attach;
                return true;
            case "promote":
                action = ContactDeduplicationAction.Promote;
                return true;
            case "skip":
                action = ContactDeduplicationAction.Skip;
                return true;
            case "delete":
                action = ContactDeduplicationAction.Delete;
                return true;
            default:
                action = default;
                return false;
        }
    }

    private static string BuildNoteKey(NoteType type, string text) =>
        $"{type}|{(NormalizeWhitespace(text) ?? string.Empty).ToLowerInvariant()}";
}
