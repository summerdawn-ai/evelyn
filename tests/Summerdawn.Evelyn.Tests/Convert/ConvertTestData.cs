using Summerdawn.Evelyn.Database.Derived.Entities;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Convert;

internal static class ConvertTestData
{
    public static ContactEntity CreateContact(string id, string displayName, params (ContactIdentityType Type, string Value)[] identities)
    {
        var identityEntities = identities
            .Select(
                (identity, index) => new ContactIdentityEntity
                {
                    Id = $"{id}-identity-{index + 1}",
                    ContactId = id,
                    Type = identity.Type,
                    Value = identity.Value,
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.EmailConversation,
                    IsPrimary = index == 0,
                    SourceConfidence = 1.0,
                    SourceEvidence = "test identity",
                })
            .ToArray();

        return new ContactEntity
        {
            Id = id,
            DisplayName = displayName,
            GivenName = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
            FamilyName = displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Any()
                ? string.Join(' ', displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1))
                : null,
            PrimaryCompany = null,
            PrimaryTitle = null,
            StrengthScore = null,
            StrengthLabel = null,
            Summary = null,
            NeedsEnrichment = false,
            NeedsDeduplication = false,
            NeedsRollup = false,
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "test contact",
            Notes = [],
            Identities = identityEntities,
        };
    }

    public static RawEmailMessageRecord CreateMessage(string messageId, string conversationId, string? subject, string sentAtUtc, string? receivedAtUtc = null, string? createdAtUtc = null) =>
        new(messageId, conversationId, subject, null, null, null, null, null, null, sentAtUtc, receivedAtUtc, createdAtUtc);

    public static RawEmailParticipantRecord CreateParticipant(string messageId, string role, string? displayName, string? address, int ordinal) =>
        new(messageId, role, displayName, address, ordinal);

    public static RawLinkedInMessageRecord CreateLinkedInMessage(long id, string conversationId, string sentAtUtc, string? subject, string? fromName, string? toName, string? senderProfileUrl = null, string? recipientProfileUrlsJson = null) =>
        new(id, conversationId, sentAtUtc, subject, subject, null, fromName, toName, senderProfileUrl, recipientProfileUrlsJson, null);

    public static RawCalendarEventRecord CreateEvent(string eventId, string? subject, string? organizerName, string? organizerAddress, string startAtUtc, string endAtUtc) =>
        new(eventId, subject, null, null, organizerName, organizerAddress, startAtUtc, endAtUtc, false, false, null, startAtUtc, endAtUtc);

    public static RawCalendarAttendeeRecord CreateAttendee(string eventId, string? displayName, string? address, int ordinal) =>
        new(eventId, "Required", displayName, address, null, null, ordinal);
}
