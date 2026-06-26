using System.Text.Json;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

using static Summerdawn.Evelyn.StringHelper;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts raw Outlook contacts into their initial derived contact and identity rows.
/// </summary>
public sealed class ContactConversionProcessor
{
    /// <summary>
    /// Converts raw Outlook contacts into derived contacts with attached seed identities and imported notes.
    /// </summary>
    /// <param name="contacts">The raw Outlook contacts.</param>
    /// <returns>The converted contact entities together with their attached identities and notes.</returns>
    public IReadOnlyList<ContactEntity> ConvertContacts(IReadOnlyCollection<ContactRecord> contacts)
    {
        var convertedContacts = new Dictionary<string, MutableContact>(StringComparer.Ordinal);

        // Outlook contacts are authoritative enough to seed first-class contacts immediately.
        foreach (var row in contacts)
        {
            string? displayName = NormalizeWhitespace(row.DisplayName);

            // Outlook-backed rows use the Graph change key as the only deterministic freshness token.
            string contactSourceReference = SourceReferenceCodec.Contact(row.ContactId);
            string? sourceVersion = row.ChangeKey;
            var contact = new MutableContact
            {
                Id = Guid.NewGuid().ToString("D"),
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.OutlookContact,
                SourceConfidence = 1.0,
                SourceEvidence = "Imported from Outlook contact.",
                SourceReference = contactSourceReference,
                SourceVersion = sourceVersion,
                DisplayName = displayName,
                GivenName = NormalizeWhitespace(row.GivenName),
                FamilyName = NormalizeWhitespace(row.Surname),
                PrimaryCompany = NormalizeWhitespace(row.CompanyName),
                PrimaryTitle = NormalizeWhitespace(row.JobTitle),
                NoteText = NormalizeWhitespace(row.PersonalNotes),
                NeedsEnrichment = true,
            };

            AddIdentity(contact, displayName, ContactIdentityType.OutlookContactId, row.ContactId, DataSourceKind.OutlookContact, DataSourceMethod.Deterministic, 1.0,
                "Immutable Outlook contact id.", SourceReferenceCodec.OutlookContactIdentity(row.ContactId), sourceVersion, row.CreatedAtUtc);

            // Outlook-owned email identities inherit the same source version because the contact row is the only source snapshot we can reconcile against.
            foreach (string address in ParseEmailAddresses(row.EmailAddressesJson))
            {
                AddIdentity(contact, displayName, ContactIdentityType.EmailAddress, address, DataSourceKind.OutlookContact, DataSourceMethod.Deterministic, 0.95,
                    "Email address from Outlook contact.", SourceReferenceCodec.OutlookEmailIdentity(row.ContactId, address.ToLowerInvariant()), sourceVersion);
            }

            convertedContacts[contact.Id] = contact;
        }

        return convertedContacts.Values
            .Select(contact => contact.ToContactEntity())
            .OrderBy(contact => contact.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Adds or upgrades one mutable identity on an in-flight converted contact.
    /// </summary>
    private static void AddIdentity(MutableContact contact, string? displayName, ContactIdentityType type, string value, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, double confidence, string evidence, string sourceReference, string? sourceVersion, string? sourceCreatedUtc = null)
    {
        // Normalize type/value pairs so repeated raw rows strengthen one identity instead of creating duplicates.
        string? lookupKey = GetLookupKey(type, value);
        if (lookupKey is null)
        {
            return;
        }

        string dictKey = $"{type}:{lookupKey}";
        if (contact.Identities.TryGetValue(dictKey, out var existing))
        {
            // Repeated raw evidence should strengthen one durable identity rather than create sibling rows with the same business meaning.
            existing.SourceConfidence = Math.Max(existing.SourceConfidence, confidence);
            existing.DisplayName = displayName ?? existing.DisplayName;
            existing.SourceReference = sourceReference;
            existing.SourceVersion = sourceVersion;
            return;
        }

        contact.Identities[dictKey] = new MutableIdentity
        {
            Id = Guid.NewGuid().ToString("D"),
            ContactId = contact.Id,
            DisplayName = displayName,
            Type = type,
            Value = type == ContactIdentityType.EmailAddress
                ? NormalizeWhitespace(value).ToLowerInvariant()
                : NormalizeWhitespace(value),
            SourceCreatedUtc = DateTime.ParseNullableAsUtc(sourceCreatedUtc),
            SourceMethod = sourceMethod,
            SourceKind = sourceKind,
            SourceConfidence = confidence,
            SourceEvidence = evidence,
            SourceReference = sourceReference,
            SourceVersion = sourceVersion,
        };
    }

    /// <summary>
    /// Produces the normalized value used to index deterministic contact identities by kind.
    /// </summary>
    private static string? GetLookupKey(ContactIdentityType identityType, string? value)
    {
        string text = NormalizeWhitespace(value) ?? string.Empty;
        if (text.Length == 0)
        {
            return null;
        }

        return identityType is ContactIdentityType.EmailAddress or ContactIdentityType.LinkedInProfileUrl or ContactIdentityType.OutlookContactId
            ? text.ToLowerInvariant()
            : text;
    }

    /// <summary>
    /// Parses raw Outlook email address payloads into distinct normalized addresses.
    /// </summary>
    /// <remarks>
    /// Outlook contact imports persist Graph's raw <c>emailAddresses</c> payload, which is an array of
    /// objects with an <c>address</c> property rather than a plain string array. Keep support for both
    /// shapes so imported raw data and test fixtures convert consistently.
    /// </remarks>
    private static string[] ParseEmailAddresses(string? json)
    {
        if (string.IsNullOrWhiteSpace(json))
        {
            return [];
        }

        var addresses = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        try
        {
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return [];
            }

            foreach (var element in document.RootElement.EnumerateArray())
            {
                if (element.ValueKind == JsonValueKind.String)
                {
                    AddEmailSegments(addresses, element.GetString());
                    continue;
                }

                if (element.ValueKind == JsonValueKind.Object
                    && element.TryGetProperty("address", out var addressProperty)
                    && addressProperty.ValueKind == JsonValueKind.String)
                {
                    AddEmailSegments(addresses, addressProperty.GetString());
                }
            }
        }
        catch (JsonException)
        {
            return [];
        }

        return addresses.ToArray();
    }

    /// <summary>
    /// Adds one or more normalized email-address segments to the stable result set.
    /// </summary>
    private static void AddEmailSegments(HashSet<string> addresses, string? value)
    {
        string normalized = NormalizeWhitespace(value) ?? string.Empty;
        foreach (string segment in normalized
                     .Split([';', ','], StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries)
                     .Select(part => part.Trim('<', '>', '"', '\'')))
        {
            if (segment.Contains('@', StringComparison.Ordinal))
            {
                addresses.Add(segment);
            }
        }
    }

    private sealed class MutableContact
    {
        public required string Id { get; init; }

        public required DataSourceMethod SourceMethod { get; init; }

        public required DataSourceKind SourceKind { get; init; }

        public required double? SourceConfidence { get; init; }

        public required string? SourceEvidence { get; init; }

        public required string SourceReference { get; init; }

        public string? SourceVersion { get; init; }

        public string? DisplayName { get; set; }

        public required bool NeedsEnrichment { get; init; }

        public DateTime? LastRollupUtc { get; init; }

        public string? GivenName { get; init; }

        public string? FamilyName { get; init; }

        public string? PrimaryCompany { get; set; }

        public string? PrimaryTitle { get; set; }

        public string? NoteText { get; init; }

        public Dictionary<string, MutableIdentity> Identities { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Materializes the mutable contact aggregate into the converted entity graph shape.
        /// </summary>
        public ContactEntity ToContactEntity()
        {
            var identities = Identities.Values
                .Select(identity => new ContactIdentityEntity
                {
                    Id = identity.Id,
                    ContactId = identity.ContactId,
                    DisplayName = identity.DisplayName,
                    Type = identity.Type,
                    Value = identity.Value,
                    SourceCreatedUtc = identity.SourceCreatedUtc,
                    SourceMethod = identity.SourceMethod,
                    SourceKind = identity.SourceKind,
                    SourceConfidence = identity.SourceConfidence,
                    SourceEvidence = identity.SourceEvidence,
                    SourceReference = identity.SourceReference,
                    SourceVersion = identity.SourceVersion,
                })
                .ToList();

            return new ContactEntity
            {
                Id = Id,
                DisplayName = DisplayName!,
                GivenName = GivenName,
                FamilyName = FamilyName,
                PrimaryCompany = PrimaryCompany,
                PrimaryTitle = PrimaryTitle,
                NeedsEnrichment = NeedsEnrichment,
                LastRollupUtc = LastRollupUtc,
                SourceMethod = SourceMethod,
                SourceKind = SourceKind,
                SourceConfidence = SourceConfidence,
                SourceEvidence = SourceEvidence,
                SourceReference = SourceReference,
                SourceVersion = SourceVersion,
                Notes = BuildImportedNotes(Id, NoteText),
                Identities = identities,
            };
        }

        private static List<ContactNoteEntity> BuildImportedNotes(string contactId, string? noteText)
        {
            if (string.IsNullOrWhiteSpace(noteText))
            {
                return [];
            }

            return
            [
                new ContactNoteEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    ContactId = contactId,
                    Type = NoteType.ImportedNote,
                    SourceKind = DataSourceKind.OutlookContact,
                    SourceMethod = DataSourceMethod.Deterministic,
                    Text = noteText.Trim(),
                },
            ];
        }
    }

    private sealed class MutableIdentity
    {
        public required string Id { get; init; }

        public required string ContactId { get; init; }

        public required string? DisplayName { get; set; }

        public required ContactIdentityType Type { get; init; }

        public required string Value { get; init; }

        public DateTime? SourceCreatedUtc { get; init; }

        public required DataSourceMethod SourceMethod { get; init; }

        public required DataSourceKind SourceKind { get; init; }

        public required double SourceConfidence { get; set; }

        public required string SourceEvidence { get; init; }

        public required string SourceReference { get; set; }

        public string? SourceVersion { get; set; }
    }
}
