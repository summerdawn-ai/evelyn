namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the parsed components of a derived interaction source reference.
/// </summary>
/// <param name="InteractionType">
/// The source interaction type prefix.
/// </param>
/// <param name="ConversationId">
/// The source conversation identifier for email or LinkedIn conversations.
/// </param>
/// <param name="First">
/// The optional first timestamp boundary encoded in the source reference.
/// </param>
/// <param name="Last">
/// The optional last timestamp boundary encoded in the source reference.
/// </param>
/// <param name="EventId">
/// The source event identifier for calendar events.
/// </param>
public sealed record ParsedSourceReference(
    string InteractionType, string? ConversationId, string? First, string? Last, string? EventId);
