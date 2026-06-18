using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts raw Outlook contacts and LinkedIn connections into their initial derived contact and identity rows.
/// </summary>
public sealed class ContactConverter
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
            string? displayName = ConversionHeuristics.BestNonEmpty(row.DisplayName, $"{row.GivenName ?? string.Empty} {row.Surname ?? string.Empty}");
            if (displayName is null)
            {
                continue;
            }

            var contact = new MutableContact
            {
                Id = Guid.NewGuid().ToString("D"),
                SourceMethod = DataSourceMethod.Deterministic,
                SourceKind = DataSourceKind.OutlookContact,
                SourceConfidence = 1.0,
                SourceEvidence = "Imported from Outlook contact.",
                DisplayName = displayName,
                GivenName = ConversionHeuristics.BestNonEmpty(row.GivenName),
                FamilyName = ConversionHeuristics.BestNonEmpty(row.Surname),
                PrimaryCompany = ConversionHeuristics.BestNonEmpty(row.CompanyName),
                PrimaryTitle = ConversionHeuristics.BestNonEmpty(row.JobTitle),
                NoteText = ConversionHeuristics.BestNonEmpty(row.PersonalNotes),
                NeedsEnrichment = true,
                NeedsRollup = false,
            };

            AddIdentity(contact, displayName, ContactIdentityType.OutlookContactId, row.ContactId, DataSourceKind.OutlookContact, DataSourceMethod.Deterministic, 1.0,
                "Immutable Outlook contact id.", row.CreatedAtUtc);
            foreach (string address in ConversionHeuristics.ParseEmailAddresses(row.EmailAddressesJson))
            {
                AddIdentity(contact, displayName, ContactIdentityType.EmailAddress, address, DataSourceKind.OutlookContact, DataSourceMethod.Deterministic, 0.95,
                    "Email address from Outlook contact.");
            }

            convertedContacts[contact.Id] = contact;
        }

        return convertedContacts.Values
            .Select(contact => contact.ToContactEntity())
            .OrderBy(contact => contact.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Converts raw LinkedIn connections into unresolved standalone identity rows.
    /// </summary>
    /// <param name="linkedInConnections">The raw LinkedIn connections.</param>
    /// <returns>The converted standalone identity rows.</returns>
    public IReadOnlyList<ContactIdentityEntity> ConvertLinkedInIdentities(IReadOnlyCollection<LinkedInConnectionRecord> linkedInConnections)
    {
        var identities = new List<ContactIdentityEntity>(linkedInConnections.Count);

        // LinkedIn connections currently seed only identities so later deduplication can attach them to contacts.
        foreach (var row in linkedInConnections)
        {
            string profileUrl = ConversionHeuristics.NormalizeWhitespace(row.ProfileUrl);
            if (profileUrl.Length == 0)
            {
                continue;
            }

            string? displayName = ConversionHeuristics.CleanLinkedInDisplayName(
                ConversionHeuristics.BestNonEmpty(row.FullName, $"{row.FirstName ?? string.Empty} {row.LastName ?? string.Empty}"));

            identities.Add(
                new ContactIdentityEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    ContactId = null,
                    DisplayName = displayName,
                    Type = ContactIdentityType.LinkedInProfileUrl,
                    Value = profileUrl,
                    SourceCreatedUtc = ConversionHeuristics.NormalizeDateToUtcMidnight(row.ConnectedOn),
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.LinkedInConnection,
                    NeedsDeduplication = true,
                    SourceConfidence = 1.0,
                    SourceEvidence = "Imported from LinkedIn connection.",
                });
        }

        return identities
            .OrderBy(identity => identity.Value, StringComparer.OrdinalIgnoreCase)
            .ThenBy(identity => identity.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Adds or upgrades one mutable identity on an in-flight converted contact.
    /// </summary>
    private static void AddIdentity(MutableContact contact, string displayName, ContactIdentityType type, string value, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, double confidence, string evidence, string? sourceCreatedUtc = null)
    {
        // Normalize type/value pairs so repeated raw rows strengthen one identity instead of creating duplicates.
        string? lookupKey = ConversionHeuristics.IdentityLookupKey(type, value);
        if (lookupKey is null)
        {
            return;
        }

        string dictKey = $"{type}:{lookupKey}";
        if (contact.Identities.TryGetValue(dictKey, out var existing))
        {
            existing.SourceConfidence = Math.Max(existing.SourceConfidence, confidence);
            existing.DisplayName = ConversionHeuristics.BestNonEmpty(existing.DisplayName, displayName) ?? displayName;
            return;
        }

        contact.Identities[dictKey] = new MutableIdentity
        {
            Id = Guid.NewGuid().ToString("D"),
            ContactId = contact.Id,
            DisplayName = displayName,
            Type = type,
            Value = type == ContactIdentityType.EmailAddress
                ? ConversionHeuristics.NormalizeWhitespace(value).ToLowerInvariant()
                : ConversionHeuristics.NormalizeWhitespace(value),
            SourceCreatedUtc = sourceCreatedUtc,
            SourceMethod = sourceMethod,
            SourceKind = sourceKind,
            NeedsDeduplication = false,
            SourceConfidence = confidence,
            SourceEvidence = evidence,
        };
    }

    private sealed class MutableContact
    {
        public required string Id { get; init; }

        public required DataSourceMethod SourceMethod { get; init; }

        public required DataSourceKind SourceKind { get; init; }

        public required double? SourceConfidence { get; init; }

        public required string? SourceEvidence { get; init; }

        public string? DisplayName { get; set; }

        public required bool NeedsEnrichment { get; init; }

        public required bool NeedsRollup { get; init; }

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
                    NeedsDeduplication = identity.NeedsDeduplication,
                    SourceConfidence = identity.SourceConfidence,
                    SourceEvidence = identity.SourceEvidence,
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
                StrengthScore = null,
                StrengthLabel = null,
                Summary = null,
                NeedsEnrichment = NeedsEnrichment,
                NeedsRollup = NeedsRollup,
                SourceMethod = SourceMethod,
                SourceKind = SourceKind,
                SourceConfidence = SourceConfidence,
                SourceEvidence = SourceEvidence,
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
                    ObservedUtc = null,
                },
            ];
        }
    }

    private sealed class MutableIdentity
    {
        public required string Id { get; init; }

        public required string ContactId { get; init; }

        public required string DisplayName { get; set; }

        public required ContactIdentityType Type { get; init; }

        public required string Value { get; init; }

        public string? SourceCreatedUtc { get; init; }

        public required DataSourceMethod SourceMethod { get; init; }

        public required DataSourceKind SourceKind { get; init; }

        public required bool NeedsDeduplication { get; init; }

        public required double SourceConfidence { get; set; }

        public required string SourceEvidence { get; init; }
    }
}
