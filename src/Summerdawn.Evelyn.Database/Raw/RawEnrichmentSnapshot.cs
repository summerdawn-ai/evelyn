namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawEnrichmentSnapshot(
    IReadOnlyList<RawContactRecord> Contacts,
    IReadOnlyList<RawLinkedInConnectionRecord> LinkedInConnections,
    IReadOnlyList<RawLinkedInMessageRecord> LinkedInMessages,
    IReadOnlyList<RawEmailMessageRecord> EmailMessages,
    IReadOnlyList<RawEmailParticipantRecord> EmailParticipants,
    IReadOnlyList<RawCalendarEventRecord> CalendarEvents,
    IReadOnlyList<RawCalendarAttendeeRecord> CalendarAttendees);
