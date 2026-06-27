namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents one Microsoft calendar event row loaded from the raw database.
/// </summary>
/// <param name="EventId">The source event identifier.</param>
/// <param name="Subject">The event subject line.</param>
/// <param name="BodyPreview">The short source preview text.</param>
/// <param name="BodyContent">The full source body payload.</param>
/// <param name="BodyText">The plain-text body extracted during import.</param>
/// <param name="OrganizerName">The organizer display name.</param>
/// <param name="OrganizerAddress">The organizer email address.</param>
/// <param name="StartAtUtc">The normalized UTC start timestamp.</param>
/// <param name="EndAtUtc">The normalized UTC end timestamp.</param>
/// <param name="IsAllDay">Indicates whether the event spans the full day.</param>
/// <param name="IsCancelled">Indicates whether the event was cancelled.</param>
/// <param name="IsOrganizer">Indicates whether the mailbox owner organized the event.</param>
/// <param name="LocationDisplayName">The source location display text.</param>
/// <param name="ChangeKey">The source version identifier reported by Microsoft Graph.</param>
/// <param name="CreatedAtUtc">The source creation timestamp.</param>
/// <param name="LastModifiedAtUtc">The source last-modified timestamp.</param>
/// <param name="Attendees">The structured attendee list stored on the event row.</param>
public sealed record MicrosoftEventRecord(string EventId, string? Subject, string? BodyPreview, string? BodyContent, string? BodyText, string? OrganizerName, string? OrganizerAddress, string? StartAtUtc, string? EndAtUtc, bool IsAllDay, bool IsCancelled, bool IsOrganizer, string? LocationDisplayName, string? ChangeKey, string? CreatedAtUtc, string? LastModifiedAtUtc, IReadOnlyList<MicrosoftEventRecord.Attendee> Attendees)
{
    /// <summary>
    /// Represents one attendee entry embedded in a Microsoft calendar event row.
    /// </summary>
    /// <param name="Role">The attendee role reported by the source system.</param>
    /// <param name="DisplayName">The attendee display name.</param>
    /// <param name="Address">The attendee email address.</param>
    /// <param name="ResponseStatus">The attendee response state.</param>
    /// <param name="ResponseTimeUtc">The UTC timestamp of the attendee response.</param>
    /// <param name="Ordinal">The stable attendee order within the source event.</param>
    public sealed record Attendee(string? Role, string? DisplayName, string? Address, string? ResponseStatus, string? ResponseTimeUtc, int Ordinal);
}
