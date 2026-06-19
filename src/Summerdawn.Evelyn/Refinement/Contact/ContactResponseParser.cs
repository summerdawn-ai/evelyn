using System.Globalization;
using System.Text.Json;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Parses the structured JSON returned by contact refinement agents.
/// </summary>
internal static class ContactResponseParser
{
    /// <summary>
    /// Parses a raw contact-enrichment response into the expected desired-state contract.
    /// </summary>
    public static ContactEnricherResult? TryParseEnrichmentResult(string response)
    {
        string trimmed = StripCodeFence(response);

        try
        {
            using var document = JsonDocument.Parse(trimmed);
            var root = document.RootElement;

            var contact = ParseContact(root);
            string? summary = ReadOptionalString(root, "summary");
            var attributes = ParseAttributes(root);
            var notes = ParseNotes(root);

            if (attributes.Count == 0 && root.TryGetProperty("topics", out var topicsElement))
            {
                attributes = ParseLegacyTopics(topicsElement);
            }

            return new ContactEnricherResult(contact, NormalizeNull(summary), attributes, notes);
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
            var observedUtc = ParseObservedUtc(ReadOptionalString(attributeElement, "observedUtc"));
            string key = BuildAttributeKey(type, relation, value);
            if (!seen.Add(key))
            {
                continue;
            }

            attributes.Add(new ContactEnrichmentAttribute(type, value, relation, observedUtc, stability));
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
            if (topic is null || !seen.Add(BuildAttributeKey(AttributeType.Topic, "about", topic)))
            {
                continue;
            }

            attributes.Add(new ContactEnrichmentAttribute(AttributeType.Topic, topic, "about", null, AttributeStability.Durable));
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

            notes.Add(new ContactEnrichmentNote(type, text, ParseObservedUtc(ReadOptionalString(noteElement, "observedUtc"))));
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

    private static DateTime? ParseObservedUtc(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return null;
        }

        if (DateOnly.TryParse(value, CultureInfo.InvariantCulture, DateTimeStyles.None, out var dateOnly))
        {
            return dateOnly.ToDateTime(TimeOnly.MinValue, DateTimeKind.Utc);
        }

        return ConversionHeuristics.ParseUtcish(value)?.UtcDateTime;
    }

    private static string? NormalizeNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string BuildAttributeKey(AttributeType type, string? relation, string value) =>
        $"{type}|{ConversionHeuristics.NormalizeWhitespace(relation).ToLowerInvariant()}|{ConversionHeuristics.NormalizeWhitespace(value).ToLowerInvariant()}";

    private static string BuildNoteKey(NoteType type, string text) =>
        $"{type}|{ConversionHeuristics.NormalizeWhitespace(text).ToLowerInvariant()}";
}
