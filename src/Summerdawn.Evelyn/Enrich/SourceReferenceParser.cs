namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Parses opaque derived interaction source references into typed components.
/// </summary>
public static class SourceReferenceParser
{
    private static readonly HashSet<string> SkippedTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "OutlookContact",
        "LinkedInConnection",
        "OutlookContactCreated",
        "LinkedInConnectionCreated",
    };

    /// <summary>
    /// Parses a source reference into a structured representation when the interaction type is enrichable.
    /// </summary>
    /// <param name="sourceReference">The opaque source reference stored on the interaction row.</param>
    /// <returns>The parsed source reference, or <see langword="null"/> when the source is unsupported.</returns>
    public static ParsedSourceReference? TryParse(string sourceReference)
    {
        if (string.IsNullOrWhiteSpace(sourceReference))
        {
            return null;
        }

        string[] typeSplit = sourceReference.Split(':', 2, StringSplitOptions.TrimEntries);
        if (typeSplit.Length != 2)
        {
            return null;
        }

        string interactionType = typeSplit[0];
        if (SkippedTypes.Contains(interactionType))
        {
            return null;
        }

        var values = typeSplit[1]
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2, StringSplitOptions.TrimEntries))
            .Where(parts => parts.Length == 2 && parts[0].Length > 0)
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.OrdinalIgnoreCase);

        return interactionType switch
        {
            "EmailConversation" when values.TryGetValue("ConversationId", out string? emailConversationId) =>
                new ParsedSourceReference(
                    interactionType,
                    emailConversationId,
                    values.GetValueOrDefault("First"),
                    values.GetValueOrDefault("Last"),
                    null),
            "LinkedInConversation" when values.TryGetValue("ConversationId", out string? linkedInConversationId) =>
                new ParsedSourceReference(
                    interactionType,
                    linkedInConversationId,
                    values.GetValueOrDefault("First"),
                    values.GetValueOrDefault("Last"),
                    null),
            "CalendarEvent" when values.TryGetValue("EventId", out string? eventId) =>
                new ParsedSourceReference(
                    interactionType,
                    null,
                    values.GetValueOrDefault("First"),
                    values.GetValueOrDefault("Last"),
                    eventId),
            _ => null,
        };
    }
}

/// <summary>
/// Represents the parsed components of a derived interaction source reference.
/// </summary>
/// <param name="InteractionType">The source interaction type prefix.</param>
/// <param name="ConversationId">The source conversation identifier for email or LinkedIn conversations.</param>
/// <param name="First">The optional first timestamp boundary encoded in the source reference.</param>
/// <param name="Last">The optional last timestamp boundary encoded in the source reference.</param>
/// <param name="EventId">The source event identifier for calendar events.</param>
public sealed record ParsedSourceReference(
    string InteractionType,
    string? ConversationId,
    string? First,
    string? Last,
    string? EventId);
