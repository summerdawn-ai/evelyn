namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawCalendarAttendeeRecord(
    string EventId,
    string? Role,
    string? DisplayName,
    string? Address,
    string? ResponseStatus,
    string? ResponseTimeUtc,
    int Ordinal);
