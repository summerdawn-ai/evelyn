using System.Globalization;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Converts raw Outlook contacts and LinkedIn connections into seeded derived contacts by merging identities across sources.
/// </summary>
public sealed class ContactConverter
{
    /// <summary>
    /// Converts raw contacts and LinkedIn connections into derived contacts, reusing an existing contact only when the LinkedIn row has a single clear name match.
    /// </summary>
    /// <param name="contacts">The raw Outlook contacts.</param>
    /// <param name="linkedInConnections">The raw LinkedIn connections.</param>
    /// <returns>The converted contacts together with their seeded identities.</returns>
    public IReadOnlyList<ConvertedContact> Convert(IReadOnlyCollection<ContactRecord> contacts, IReadOnlyCollection<LinkedInConnectionRecord> linkedInConnections)
    {
        var convertedContacts = new Dictionary<string, MutableContact>(StringComparer.Ordinal);

        // Seed the graph from Outlook first because those rows provide the strongest email-backed identities.
        foreach (var row in contacts)
        {
            string? displayName = ConversionHeuristics.BestNonEmpty(row.DisplayName, $"{row.GivenName ?? string.Empty} {row.Surname ?? string.Empty}");
            if (displayName is null)
            {
                continue;
            }

            string sourceObservedUtc = ConversionHeuristics.BestNonEmpty(row.CreatedAtUtc, row.LastModifiedAtUtc) ??
                DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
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
                NeedsDeduplication = false,
                NeedsRollup = false,
            };

            AddIdentity(contact, ContactIdentityType.OutlookContactId, row.ContactId, DataSourceKind.OutlookContact, DataSourceMethod.Deterministic, true, 1.0,
                "Immutable Outlook contact id.", sourceObservedUtc);
            foreach (string address in ConversionHeuristics.ParseEmailAddresses(row.EmailAddressesJson))
            {
                AddIdentity(contact, ContactIdentityType.EmailAddress, address, DataSourceKind.OutlookContact, DataSourceMethod.Deterministic, false, 0.95,
                    "Email address from Outlook contact.", sourceObservedUtc);
            }

            convertedContacts[contact.Id] = contact;
        }

        // Fold LinkedIn connections into that seed graph when a name maps to exactly one existing contact.
        var nameIndex = BuildNameIndex(convertedContacts.Values);
        foreach (var row in linkedInConnections)
        {
            string? fullName = ConversionHeuristics.CleanLinkedInDisplayName(
                ConversionHeuristics.BestNonEmpty(row.FullName, $"{row.FirstName ?? string.Empty} {row.LastName ?? string.Empty}"));
            if (fullName is null)
            {
                continue;
            }

            (string? givenName, string? familyName) = ConversionHeuristics.SplitDisplayName(fullName);
            var candidateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in ConversionHeuristics.NameKeys(fullName))
            {
                if (nameIndex.TryGetValue(key, out var matches))
                {
                    candidateIds.UnionWith(matches);
                }
            }

            MutableContact contact;
            if (candidateIds.Count == 1)
            {
                contact = convertedContacts[candidateIds.Single()];
            }
            else
            {
                contact = new MutableContact
                {
                    Id = Guid.NewGuid().ToString("D"),
                    SourceMethod = DataSourceMethod.Deterministic,
                    SourceKind = DataSourceKind.LinkedInConnection,
                    SourceConfidence = 1.0,
                    SourceEvidence = "Imported from LinkedIn connection.",
                    DisplayName = fullName,
                    GivenName = givenName,
                    FamilyName = familyName,
                    PrimaryCompany = ConversionHeuristics.BestNonEmpty(row.Company),
                    PrimaryTitle = ConversionHeuristics.BestNonEmpty(row.Position),
                    NeedsEnrichment = true,
                    NeedsDeduplication = false,
                    NeedsRollup = false,
                };

                convertedContacts[contact.Id] = contact;
                AddNameIndexEntry(nameIndex, contact);
            }

            // Upgrade the selected contact with LinkedIn-specific metadata even when it merged into an Outlook contact.
            contact.PrimaryCompany = ConversionHeuristics.BestNonEmpty(contact.PrimaryCompany, row.Company);
            contact.PrimaryTitle = ConversionHeuristics.BestNonEmpty(contact.PrimaryTitle, row.Position);
            string interactionTimestamp = ConversionHeuristics.NormalizeDateToUtcMidnight(row.ConnectedOn) ??
                DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);

            AddIdentity(
                contact, ContactIdentityType.LinkedInProfileUrl, row.ProfileUrl, DataSourceKind.LinkedInConnection, DataSourceMethod.Deterministic, true, 1.0,
                "LinkedIn profile URL from connections export.", interactionTimestamp);
            if (!string.IsNullOrWhiteSpace(row.EmailAddress))
            {
                AddIdentity(
                    contact, ContactIdentityType.EmailAddress, row.EmailAddress!, DataSourceKind.LinkedInConnection, DataSourceMethod.Deterministic, false, 0.75,
                    "Email address from LinkedIn connections export.", interactionTimestamp);
            }
        }

        return convertedContacts.Values
            .Select(contact => contact.ToConvertedContact())
            .OrderBy(contact => contact.Contact.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Adds or upgrades one mutable identity on an in-flight converted contact.
    /// </summary>
    private static void AddIdentity(MutableContact contact, ContactIdentityType type, string value, DataSourceKind sourceKind, DataSourceMethod sourceMethod, bool isPrimary,
        double confidence, string evidence, string sourceObservedUtc)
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
            existing.IsPrimary |= isPrimary;
            existing.SourceConfidence = Math.Max(existing.SourceConfidence, confidence);
            return;
        }

        contact.Identities[dictKey] = new MutableIdentity
        {
            Id = Guid.NewGuid().ToString("D"),
            ContactId = contact.Id,
            Type = type,
            Value = ConversionHeuristics.NormalizeWhitespace(value),
            SourceMethod = sourceMethod,
            SourceKind = sourceKind,
            IsPrimary = isPrimary,
            SourceConfidence = confidence,
            SourceEvidence = evidence,
            SourceObservedUtc = sourceObservedUtc,
        };
    }

    private static Dictionary<string, HashSet<string>> BuildNameIndex(IEnumerable<MutableContact> contacts)
    {
        var index = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var contact in contacts)
        {
            AddNameIndexEntry(index, contact);
        }

        return index;
    }

    private static void AddNameIndexEntry(Dictionary<string, HashSet<string>> index, MutableContact contact)
    {
        foreach (string key in ConversionHeuristics.NameKeys(contact.DisplayName, $"{contact.GivenName ?? string.Empty} {contact.FamilyName ?? string.Empty}"))
        {
            if (!index.TryGetValue(key, out var matches))
            {
                matches = [];
                index[key] = matches;
            }

            matches.Add(contact.Id);
        }
    }

    private sealed class MutableContact
    {
        public required string Id { get; init; }

        public required DataSourceMethod SourceMethod { get; init; }

        public required DataSourceKind SourceKind { get; init; }

        public required double? SourceConfidence { get; init; }

        public required string? SourceEvidence { get; init; }

        public required string DisplayName { get; set; }

        public required bool NeedsEnrichment { get; init; }

        public required bool NeedsDeduplication { get; init; }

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
        public ConvertedContact ToConvertedContact()
        {
            var identities = Identities.Values
                .Select(
                    identity => new ConvertedContactIdentity
                    {
                        Identity = new ContactIdentityEntity
                        {
                            Id = identity.Id,
                            ContactId = identity.ContactId,
                            Type = identity.Type,
                            Value = identity.Value,
                            SourceMethod = identity.SourceMethod,
                            SourceKind = identity.SourceKind,
                            IsPrimary = identity.IsPrimary,
                            SourceConfidence = identity.SourceConfidence,
                            SourceEvidence = identity.SourceEvidence,
                        },
                        SourceObservedUtc = identity.SourceObservedUtc,
                    })
                .ToList();

            var contact = new ContactEntity
            {
                Id = Id,
                DisplayName = DisplayName,
                GivenName = GivenName,
                FamilyName = FamilyName,
                PrimaryCompany = PrimaryCompany,
                PrimaryTitle = PrimaryTitle,
                StrengthScore = null,
                StrengthLabel = null,
                Summary = null,
                NeedsEnrichment = NeedsEnrichment,
                NeedsDeduplication = NeedsDeduplication,
                NeedsRollup = NeedsRollup,
                SourceMethod = SourceMethod,
                SourceKind = SourceKind,
                SourceConfidence = SourceConfidence,
                SourceEvidence = SourceEvidence,
                Notes = BuildImportedNotes(Id, NoteText),
                Identities = identities.Select(identity => identity.Identity).ToList(),
            };

            return new ConvertedContact
            {
                Contact = contact,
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

        public required ContactIdentityType Type { get; init; }

        public required string Value { get; init; }

        public required DataSourceMethod SourceMethod { get; init; }

        public required DataSourceKind SourceKind { get; init; }

        public required bool IsPrimary { get; set; }

        public required double SourceConfidence { get; set; }

        public required string SourceEvidence { get; init; }

        public required string SourceObservedUtc { get; init; }
    }
}
