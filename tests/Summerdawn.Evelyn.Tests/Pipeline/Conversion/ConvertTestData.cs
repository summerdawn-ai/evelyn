using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Tests.Pipeline.Conversion;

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
            SourceMethod = DataSourceMethod.Deterministic,
            SourceKind = DataSourceKind.EmailConversation,
            SourceConfidence = 1.0,
            SourceEvidence = "test contact",
            Identities = identityEntities,
        };
    }

    public static MicrosoftEmailRecord CreateMessage(string messageId, string conversationId, string? subject, string sentAtUtc, string? receivedAtUtc = null, string? createdAtUtc = null,
        params MicrosoftEmailRecord.Participant[] participants) =>
        new(messageId, conversationId, subject, null, null, null, null, null, DateTime.ParseAsUtc(sentAtUtc), DateTime.ParseNullableAsUtc(receivedAtUtc), null, DateTime.ParseNullableAsUtc(createdAtUtc), participants);

    public static MicrosoftEmailRecord.Participant CreateParticipant(string role, string? displayName, string? address, int ordinal) =>
        new(role, displayName, address, ordinal);

    public static LinkedInMessageRecord CreateLinkedInMessage(long id, string conversationId, string sentAtUtc, string? subject, string? fromName, string? toName, string? senderProfileUrl = null, string? recipientProfileUrlsJson = null) =>
        new(id, conversationId, DateTime.ParseAsUtc(sentAtUtc), subject, subject, null, fromName, toName, senderProfileUrl, recipientProfileUrlsJson, null);

    public static MicrosoftEventRecord CreateEvent(string eventId, string? subject, string? organizerName, string? organizerAddress, string startAtUtc, string endAtUtc,
        params MicrosoftEventRecord.Attendee[] attendees) =>
        new(eventId, subject, null, null, null, organizerName, organizerAddress, DateTime.ParseAsUtc(startAtUtc), DateTime.ParseAsUtc(endAtUtc), false, false, false, null, null, DateTime.ParseAsUtc(startAtUtc), DateTime.ParseAsUtc(endAtUtc), attendees);

    public static MicrosoftEventRecord.Attendee CreateAttendee(string? displayName, string? address, int ordinal) =>
        new("Required", displayName, address, null, ordinal);
}
