namespace Summerdawn.Evelyn.Database.Raw;

/// <summary>
/// Represents the raw source bundle used by convert and enrich workflows.
/// </summary>
/// <param name="Contacts">The raw Outlook contacts.</param>
/// <param name="LinkedInConnections">The raw LinkedIn connections.</param>
/// <param name="LinkedInMessages">The raw LinkedIn inbox messages.</param>
/// <param name="EmailMessages">The raw email messages.</param>
/// <param name="EmailParticipants">The raw email participant rows.</param>
/// <param name="CalendarEvents">The raw calendar events.</param>
/// <param name="CalendarAttendees">The raw calendar attendee rows.</param>
public sealed record RawEnrichmentSnapshot(
    IReadOnlyList<RawContactRecord> Contacts, IReadOnlyList<RawLinkedInConnectionRecord> LinkedInConnections,
    IReadOnlyList<RawLinkedInMessageRecord> LinkedInMessages, IReadOnlyList<RawEmailMessageRecord> EmailMessages,
    IReadOnlyList<RawEmailParticipantRecord> EmailParticipants, IReadOnlyList<RawCalendarEventRecord> CalendarEvents,
    IReadOnlyList<RawCalendarAttendeeRecord> CalendarAttendees);
