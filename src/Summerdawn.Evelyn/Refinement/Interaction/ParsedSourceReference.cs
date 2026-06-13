using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents the parsed components of a derived interaction source reference.
/// </summary>
/// <param name="SourceKind">The source interaction kind.</param>
/// <param name="ConversationId">The source conversation identifier for email or LinkedIn conversations.</param>
/// <param name="First">The optional first timestamp boundary encoded in the source reference.</param>
/// <param name="Last">The optional last timestamp boundary encoded in the source reference.</param>
/// <param name="EventId">The source event identifier for calendar events.</param>
public sealed record ParsedSourceReference(DataSourceKind SourceKind, string? ConversationId, string? First, string? Last, string? EventId);
