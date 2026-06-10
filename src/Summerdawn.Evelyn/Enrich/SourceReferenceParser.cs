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
    /// Gets the interaction types that can proceed through stage-three interaction enrichment.
    /// </summary>
    public static IReadOnlyList<string> EnrichableInteractionTypes { get; } =
    [
        "EmailConversation",
        "LinkedInConversation",
        "CalendarEvent",
    ];

    /// <summary>
    /// Parses a source reference into a structured representation when the interaction type is enrichable.
    /// </summary>
    /// <param name="sourceReference">The opaque source reference stored on the interaction row.</param>
    /// <returns>The parsed source reference, or <see langword="null"/> when the interaction type is not enrichable.</returns>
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
                new ParsedSourceReference(interactionType, emailConversationId, values.GetValueOrDefault("First"), values.GetValueOrDefault("Last"), null),
            "LinkedInConversation" when values.TryGetValue("ConversationId", out string? linkedInConversationId) =>
                new ParsedSourceReference(interactionType, linkedInConversationId, values.GetValueOrDefault("First"), values.GetValueOrDefault("Last"), null),
            "CalendarEvent" when values.TryGetValue("EventId", out string? eventId) =>
                new ParsedSourceReference(interactionType, null, values.GetValueOrDefault("First"), values.GetValueOrDefault("Last"), eventId),
            _ => null,
        };
    }
}
