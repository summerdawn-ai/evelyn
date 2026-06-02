using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Tests.Convert;

internal static class ConvertTestData
{
    public static ContactRecordWithIdentities CreateContact(
        string id,
        string displayName,
        params (string Kind, string Value)[] identities)
    {
        ContactRecord contact = new(
            id,
            DerivedProcessingStates.Provisional,
            "Derived",
            displayName,
            displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).FirstOrDefault(),
            displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1).Any()
                ? string.Join(' ', displayName.Split(' ', StringSplitOptions.RemoveEmptyEntries).Skip(1))
                : null,
            null,
            null,
            null,
            null,
            null,
            null,
            null,
            "2025-01-01T00:00:00Z",
            "2025-01-01T00:00:00Z");

        var identityRecords = identities
            .Select(
                (identity, index) => new ContactIdentityRecord(
                    $"{id}-identity-{index + 1}",
                    id,
                    identity.Kind,
                    identity.Value,
                    "Derived",
                    index == 0,
                    1.0,
                    "test identity",
                    "2025-01-01T00:00:00Z"))
            .ToArray();

        return ContactRecordWithIdentities.Create(contact, identityRecords);
    }

    public static RawEmailMessageRecord CreateMessage(
        string messageId,
        string conversationId,
        string? subject,
        string sentAtUtc,
        string? receivedAtUtc = null,
        string? createdAtUtc = null) =>
        new(
            messageId,
            conversationId,
            subject,
            null,
            null,
            null,
            null,
            null,
            null,
            sentAtUtc,
            receivedAtUtc,
            createdAtUtc);

    public static RawEmailParticipantRecord CreateParticipant(
        string messageId,
        string role,
        string? displayName,
        string? address,
        int ordinal) =>
        new(
            messageId,
            role,
            displayName,
            address,
            ordinal);

    public static RawLinkedInMessageRecord CreateLinkedInMessage(
        long id,
        string conversationId,
        string sentAtUtc,
        string? subject,
        string? fromName,
        string? toName,
        string? senderProfileUrl = null,
        string? recipientProfileUrlsJson = null) =>
        new(
            id,
            conversationId,
            sentAtUtc,
            subject,
            subject,
            null,
            fromName,
            toName,
            senderProfileUrl,
            recipientProfileUrlsJson,
            null);

    public static RawCalendarEventRecord CreateEvent(
        string eventId,
        string? subject,
        string? organizerName,
        string? organizerAddress,
        string startAtUtc,
        string endAtUtc) =>
        new(
            eventId,
            subject,
            null,
            null,
            organizerName,
            organizerAddress,
            startAtUtc,
            endAtUtc,
            false,
            false,
            null,
            startAtUtc,
            endAtUtc);

    public static RawCalendarAttendeeRecord CreateAttendee(
        string eventId,
        string? displayName,
        string? address,
        int ordinal) =>
        new(
            eventId,
            "Required",
            displayName,
            address,
            null,
            null,
            ordinal);
}
