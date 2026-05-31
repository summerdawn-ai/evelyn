namespace Summerdawn.Evelyn.Database.Clean;

/// <summary>
/// Represents the raw snapshot used to rebuild the deterministic clean enrichment projection.
/// </summary>
public sealed record RawEnrichmentSnapshot(
    IReadOnlyList<RawContactRecord> Contacts,
    IReadOnlyList<RawLinkedInConnectionRecord> LinkedInConnections,
    IReadOnlyList<RawLinkedInMessageRecord> LinkedInMessages,
    IReadOnlyList<RawEmailMessageRecord> EmailMessages,
    IReadOnlyList<RawEmailParticipantRecord> EmailParticipants,
    IReadOnlyList<RawCalendarEventRecord> CalendarEvents,
    IReadOnlyList<RawCalendarAttendeeRecord> CalendarAttendees);

/// <summary>
/// Represents a raw Outlook contact row used during deterministic enrichment.
/// </summary>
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

/// <summary>
/// Represents a raw LinkedIn connection row used during deterministic enrichment.
/// </summary>
public sealed record RawLinkedInConnectionRecord(
    string ProfileUrl,
    string? FirstName,
    string? LastName,
    string? FullName,
    string? Company,
    string? Position,
    string? ConnectedOn,
    string? EmailAddress);

/// <summary>
/// Represents a raw LinkedIn message row used during deterministic enrichment.
/// </summary>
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

/// <summary>
/// Represents a raw email message row used during deterministic enrichment and LLM prompting.
/// </summary>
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

/// <summary>
/// Represents a raw email participant row used during deterministic enrichment and LLM prompting.
/// </summary>
public sealed record RawEmailParticipantRecord(
    string MessageId,
    string Role,
    string? DisplayName,
    string? Address,
    int Ordinal);

/// <summary>
/// Represents a raw calendar event row used during deterministic enrichment and LLM prompting.
/// </summary>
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

/// <summary>
/// Represents a raw calendar attendee row used during deterministic enrichment and LLM prompting.
/// </summary>
public sealed record RawCalendarAttendeeRecord(
    string EventId,
    string? Role,
    string? DisplayName,
    string? Address,
    string? ResponseStatus,
    string? ResponseTimeUtc,
    int Ordinal);

/// <summary>
/// Represents the deterministic clean projection that should be persisted as a unit.
/// </summary>
public sealed record DeterministicBuildResult(
    IReadOnlyList<CleanContactRecord> Contacts,
    IReadOnlyList<CleanContactIdentityRecord> ContactIdentities,
    IReadOnlyList<CleanContactAttributeRecord> ContactAttributes,
    IReadOnlyList<CleanInteractionRecord> Interactions,
    IReadOnlyList<CleanInteractionContactRecord> InteractionContacts,
    IReadOnlyList<CleanSourceProcessingRecord> SourceProcessing);

/// <summary>
/// Represents a clean contact row to persist.
/// </summary>
public sealed record CleanContactRecord(
    string ContactId,
    string DisplayName,
    string? GivenName,
    string? FamilyName,
    string? PrimaryCompany,
    string? PrimaryTitle,
    string? Category,
    double? StrengthScore,
    string? StrengthLabel,
    string? LocationText,
    string? Summary,
    string? AnalysisNotes,
    string CreatedAtUtc,
    string UpdatedAtUtc,
    string? Notes);

/// <summary>
/// Represents a clean contact identity row to persist.
/// </summary>
public sealed record CleanContactIdentityRecord(
    string ContactId,
    string IdentityType,
    string IdentityValue,
    string? SourceSystem,
    bool IsPrimary,
    double? Confidence,
    string? AnalysisNotes);

/// <summary>
/// Represents a clean contact attribute row to persist.
/// </summary>
public sealed record CleanContactAttributeRecord(
    string ContactId,
    string AttributeType,
    string AttributeValue,
    string AttributeStatus,
    double? Confidence,
    string? SourceSummary,
    string? SourceInteractionId,
    string? ValidFromUtc,
    string? ValidToUtc,
    string? AnalysisNotes);

/// <summary>
/// Represents a clean interaction row to persist.
/// </summary>
public sealed record CleanInteractionRecord(
    string InteractionId,
    string InteractionType,
    string? Description,
    string? Summary,
    string? StartedAtUtc,
    string? EndedAtUtc,
    string? LocationText,
    string SourceSystem,
    string SourceEntityType,
    string SourceEntityId,
    double? Confidence,
    string? AnalysisNotes,
    string CreatedAtUtc);

/// <summary>
/// Represents a clean interaction-contact link row to persist.
/// </summary>
public sealed record CleanInteractionContactRecord(
    string InteractionId,
    string ContactId,
    string? Role,
    double? Confidence,
    string? Evidence);

/// <summary>
/// Represents a clean source-processing row to persist.
/// </summary>
public sealed record CleanSourceProcessingRecord(
    string SourceSystem,
    string SourceEntityType,
    string SourceEntityId,
    string? SourceTitle,
    string Status,
    string ProcessedAtUtc,
    string? MatchedContactIdsJson,
    string? Reason);

/// <summary>
/// Represents a clean interaction that is ready for LLM-based summary enrichment.
/// </summary>
public sealed record InteractionEnrichmentCandidate(
    string InteractionId,
    string InteractionType,
    string? Description,
    string? StartedAtUtc,
    string? EndedAtUtc,
    string? LocationText,
    string SourceEntityId,
    IReadOnlyList<string> ParticipantNames);

/// <summary>
/// Represents the raw source material used to enrich a clean interaction.
/// </summary>
public sealed record InteractionEnrichmentSource(
    string InteractionType,
    string SourceEntityId,
    string? Subject,
    string? Body,
    string? OrganizerName,
    string? OrganizerAddress,
    string? LocationText,
    IReadOnlyList<RawEmailMessageRecord> EmailMessages,
    IReadOnlyList<RawEmailParticipantRecord> EmailParticipants,
    IReadOnlyList<RawLinkedInMessageRecord> LinkedInMessages,
    IReadOnlyList<RawCalendarAttendeeRecord> CalendarAttendees);

/// <summary>
/// Represents the LLM-based enrichment output that should be written back to the clean database.
/// </summary>
public sealed record InteractionEnrichmentResult(
    string InteractionId,
    string? Summary,
    IReadOnlyList<string> Topics,
    string SourceMethod,
    string ProgressAttributeType,
    string ProcessedAtUtc);

/// <summary>
/// Represents a public LinkedIn profile payload to persist.
/// </summary>
public sealed record LinkedInProfileRecord(
    string LinkedInProfileUrl,
    string? Username,
    long? LinkedInId,
    string? LinkedInUrn,
    int? FetchStatus,
    string FetchedAtUtc,
    string? Summary,
    string? Headline,
    string? Location,
    string? Industry,
    string? ProfilePictureUrl,
    long? FollowerCount,
    long? ConnectionsCount,
    string? RawJson);
