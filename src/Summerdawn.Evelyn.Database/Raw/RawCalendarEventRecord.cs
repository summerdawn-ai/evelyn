namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawCalendarEventRecord(
    string EventId,
    string? Subject,
    string? BodyPreview,
    string? BodyContent,
    string? OrganizerName,
    string? OrganizerAddress,
    string? StartAtUtc,
    string? EndAtUtc,
    bool IsAllDay,
    bool IsCancelled,
    string? LocationDisplayName,
    string? CreatedAtUtc,
    string? LastModifiedAtUtc);
