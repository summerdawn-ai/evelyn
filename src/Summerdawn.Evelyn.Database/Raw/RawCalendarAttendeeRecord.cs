namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one raw calendar attendee row loaded from the import database.
/// </summary>
/// <param name="EventId">The source event identifier.</param>
/// <param name="Role">The attendee role reported by the source system.</param>
/// <param name="DisplayName">The attendee display name.</param>
/// <param name="Address">The attendee email address.</param>
/// <param name="ResponseStatus">The attendee response state.</param>
/// <param name="ResponseTimeUtc">The UTC timestamp of the attendee response.</param>
/// <param name="Ordinal">The stable attendee order within the source event.</param>
public sealed record RawCalendarAttendeeRecord(
    string EventId,
    string? Role,
    string? DisplayName,
    string? Address,
    string? ResponseStatus,
    string? ResponseTimeUtc,
    int Ordinal);
