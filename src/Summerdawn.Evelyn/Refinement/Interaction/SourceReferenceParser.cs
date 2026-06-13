using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Parses derived interaction source references into typed components.
/// </summary>
public static class SourceReferenceParser
{
    /// <summary>
    /// Gets the interaction types that can proceed through stage-three interaction enrichment.
    /// </summary>
    public static IReadOnlyList<InteractionType> EnrichableInteractionTypes { get; } =
    [
        InteractionType.EmailConversation,
        InteractionType.LinkedInConversation,
        InteractionType.CalendarEvent,
    ];

    /// <summary>
    /// Parses a source reference into a structured representation when the interaction type is enrichable.
    /// </summary>
    /// <param name="sourceKind">The interaction source kind stored on the interaction row.</param>
    /// <param name="sourceReference">The source reference payload stored on the interaction row.</param>
    /// <returns>The parsed source reference, or <see langword="null"/> when the interaction type is not enrichable.</returns>
    public static ParsedSourceReference? TryParse(DataSourceKind sourceKind, string sourceReference)
    {
        if (string.IsNullOrWhiteSpace(sourceReference))
        {
            return null;
        }

        var values = sourceReference
            .Split(';', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
            .Select(part => part.Split('=', 2, StringSplitOptions.TrimEntries))
            .Where(parts => parts.Length == 2 && parts[0].Length > 0)
            .ToDictionary(parts => parts[0], parts => parts[1], StringComparer.OrdinalIgnoreCase);

        return sourceKind switch
        {
            DataSourceKind.EmailConversation when values.TryGetValue("ConversationId", out string? emailConversationId) =>
                new ParsedSourceReference(sourceKind, emailConversationId, values.GetValueOrDefault("First"), values.GetValueOrDefault("Last"), null),
            DataSourceKind.LinkedInConversation when values.TryGetValue("ConversationId", out string? linkedInConversationId) =>
                new ParsedSourceReference(sourceKind, linkedInConversationId, values.GetValueOrDefault("First"), values.GetValueOrDefault("Last"), null),
            DataSourceKind.CalendarEvent when values.TryGetValue("EventId", out string? eventId) =>
                new ParsedSourceReference(sourceKind, null, values.GetValueOrDefault("First"), values.GetValueOrDefault("Last"), eventId),
            _ => null,
        };
    }
}
