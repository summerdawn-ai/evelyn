namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one raw calendar event row loaded from the import database.
/// </summary>
/// <param name="EventId">The source event identifier.</param>
/// <param name="Subject">The event subject line.</param>
/// <param name="BodyPreview">The short source preview text.</param>
/// <param name="BodyContent">The full source body payload.</param>
/// <param name="OrganizerName">The organizer display name.</param>
/// <param name="OrganizerAddress">The organizer email address.</param>
/// <param name="StartAtUtc">The normalized UTC start timestamp.</param>
/// <param name="EndAtUtc">The normalized UTC end timestamp.</param>
/// <param name="IsAllDay">Indicates whether the event spans the full day.</param>
/// <param name="IsCancelled">Indicates whether the event was cancelled.</param>
/// <param name="LocationDisplayName">The source location display text.</param>
/// <param name="CreatedAtUtc">The source creation timestamp.</param>
/// <param name="LastModifiedAtUtc">The source last-modified timestamp.</param>
public sealed record RawCalendarEventRecord(
    string EventId, string? Subject, string? BodyPreview, string? BodyContent, string? OrganizerName,
    string? OrganizerAddress, string? StartAtUtc, string? EndAtUtc, bool IsAllDay, bool IsCancelled,
    string? LocationDisplayName, string? CreatedAtUtc, string? LastModifiedAtUtc);
