namespace Summerdawn.Evelyn.Database.Raw;

public sealed record RawEnrichmentSnapshot(
    IReadOnlyList<RawContactRecord> Contacts,
    IReadOnlyList<RawLinkedInConnectionRecord> LinkedInConnections,
    IReadOnlyList<RawLinkedInMessageRecord> LinkedInMessages,
    IReadOnlyList<RawEmailMessageRecord> EmailMessages,
    IReadOnlyList<RawEmailParticipantRecord> EmailParticipants,
    IReadOnlyList<RawCalendarEventRecord> CalendarEvents,
    IReadOnlyList<RawCalendarAttendeeRecord> CalendarAttendees);

public sealed record RawContactRecord(
    string ContactId,
    string? DisplayName,
    string? GivenName,
    string? Surname,
    string? CompanyName,
    string? JobTitle,
    string? PersonalNotes,
    string? MobilePhone,
    string? BusinessPhonesJson,
    string? HomePhonesJson,
    string? EmailAddressesJson,
    string? CategoriesJson,
    string? CreatedAtUtc,
    string? LastModifiedAtUtc);

public sealed record RawLinkedInConnectionRecord(
    string ProfileUrl,
    string? FirstName,
    string? LastName,
    string? FullName,
    string? Company,
    string? Position,
    string? ConnectedOn,
    string? EmailAddress);

public sealed record RawLinkedInMessageRecord(
    long Id,
    string ConversationId,
    string SentAtUtc,
    string? Subject,
    string? ConversationTitle,
    string? Folder,
    string? FromName,
    string? ToName,
    string? SenderProfileUrl,
    string? RecipientProfileUrlsJson,
    string? Content);

public sealed record RawEmailMessageRecord(
    string MessageId,
    string? ConversationId,
    string? Subject,
    string? BodyPreview,
    string? BodyContent,
    string? FromName,
    string? FromAddress,
    string? SenderName,
    string? SenderAddress,
    string? SentAtUtc,
    string? ReceivedAtUtc,
    string? CreatedAtUtc);

public sealed record RawEmailParticipantRecord(
    string MessageId,
    string Role,
    string? DisplayName,
    string? Address,
    int Ordinal);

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

public sealed record RawCalendarAttendeeRecord(
    string EventId,
    string? Role,
    string? DisplayName,
    string? Address,
    string? ResponseStatus,
    string? ResponseTimeUtc,
    int Ordinal);
