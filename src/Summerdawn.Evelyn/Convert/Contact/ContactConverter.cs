using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Converts raw Outlook contacts and LinkedIn connections into seeded derived contacts.
/// </summary>
public sealed class ContactConverter
{
    /// <summary>
    /// Converts the supplied raw contacts and LinkedIn connections into derived contacts.
    /// </summary>
    /// <param name="contacts">The raw Outlook contacts.</param>
    /// <param name="linkedInConnections">The raw LinkedIn connections.</param>
    /// <returns>The converted contacts.</returns>
    public IReadOnlyList<ContactRecordWithIdentities> Convert(
        IReadOnlyCollection<RawContactRecord> contacts,
        IReadOnlyCollection<RawLinkedInConnectionRecord> linkedInConnections)
    {
        var convertedContacts = new Dictionary<string, MutableContact>(StringComparer.Ordinal);

        foreach (var row in contacts)
        {
            string? displayName = ConvertHeuristics.BestNonEmpty(row.DisplayName, $"{row.GivenName ?? string.Empty} {row.Surname ?? string.Empty}");
            if (displayName is null)
            {
                continue;
            }

            string timestamp = ConvertHeuristics.BestNonEmpty(row.CreatedAtUtc, row.LastModifiedAtUtc) ??
                DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

            var contact = new MutableContact
            {
                Id = $"Outlook:{row.ContactId}",
                ProcessingState = DerivedProcessingStates.Provisional,
                SourceKind = "OutlookContact",
                DisplayName = displayName,
                GivenName = ConvertHeuristics.BestNonEmpty(row.GivenName),
                FamilyName = ConvertHeuristics.BestNonEmpty(row.Surname),
                PrimaryCompany = ConvertHeuristics.BestNonEmpty(row.CompanyName),
                PrimaryTitle = ConvertHeuristics.BestNonEmpty(row.JobTitle),
                Category = ConvertHeuristics.InferCategory(displayName, row.JobTitle, row.CompanyName),
                Notes = ConvertHeuristics.BestNonEmpty(row.PersonalNotes),
                CreatedAtUtc = timestamp,
                UpdatedAtUtc = timestamp,
            };

            AddIdentity(contact, "OutlookContactId", row.ContactId, "OutlookContact", true, 1.0, "Immutable Outlook contact id.", timestamp);
            foreach (string address in ConvertHeuristics.ParseEmailAddresses(row.EmailAddressesJson))
            {
                AddIdentity(contact, "EmailAddress", address, "OutlookContact", false, 0.95, "Email address from Outlook contact.", timestamp);
            }

            convertedContacts[contact.Id] = contact;
        }

        foreach (var row in linkedInConnections)
        {
            string? fullName = ConvertHeuristics.BestNonEmpty(row.FullName, $"{row.FirstName ?? string.Empty} {row.LastName ?? string.Empty}");
            if (fullName is null)
            {
                continue;
            }

            var index = ContactLookupIndex.Create(convertedContacts.Values.Select(contact => contact.ToRecord()));
            var candidateIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (string key in ConvertHeuristics.NameKeys(fullName, $"{row.FirstName ?? string.Empty} {row.LastName ?? string.Empty}"))
            {
                if (index.NameIndex.TryGetValue(key, out var matches))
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
                string timestamp = ConvertHeuristics.NormalizeDateToUtcMidnight(row.ConnectedOn) ??
                    DateTimeOffset.UtcNow.ToString("yyyy-MM-ddTHH:mm:ssZ");

                contact = new MutableContact
                {
                    Id = $"LinkedIn:{ConvertHeuristics.Sha1Short(row.ProfileUrl)}",
                    ProcessingState = DerivedProcessingStates.Provisional,
                    SourceKind = "LinkedInConnection",
                    DisplayName = fullName,
                    GivenName = ConvertHeuristics.BestNonEmpty(row.FirstName),
                    FamilyName = ConvertHeuristics.BestNonEmpty(row.LastName),
                    PrimaryCompany = ConvertHeuristics.BestNonEmpty(row.Company),
                    PrimaryTitle = ConvertHeuristics.BestNonEmpty(row.Position),
                    Category = ConvertHeuristics.InferCategory(fullName, row.Position, row.Company),
                    CreatedAtUtc = timestamp,
                    UpdatedAtUtc = timestamp,
                };

                convertedContacts[contact.Id] = contact;
            }

            contact.PrimaryCompany = ConvertHeuristics.BestNonEmpty(contact.PrimaryCompany, row.Company);
            contact.PrimaryTitle = ConvertHeuristics.BestNonEmpty(contact.PrimaryTitle, row.Position);
            contact.Category ??= ConvertHeuristics.InferCategory(contact.DisplayName, contact.PrimaryTitle, contact.PrimaryCompany);

            string interactionTimestamp = ConvertHeuristics.NormalizeDateToUtcMidnight(row.ConnectedOn) ??
                contact.CreatedAtUtc;

            AddIdentity(contact, "LinkedInProfileUrl", row.ProfileUrl, "LinkedInConnection", true, 1.0, "LinkedIn profile URL from connections export.", interactionTimestamp);
            if (!string.IsNullOrWhiteSpace(row.EmailAddress))
            {
                AddIdentity(contact, "EmailAddress", row.EmailAddress!, "LinkedInConnection", false, 0.75, "Email address from LinkedIn connections export.", interactionTimestamp);
            }
        }

        return convertedContacts.Values
            .Select(contact => contact.ToRecord())
            .OrderBy(contact => contact.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    /// <summary>
    /// Adds or upgrades one mutable identity on an in-flight converted contact.
    /// </summary>
    private static void AddIdentity(
        MutableContact contact,
        string kind,
        string value,
        string sourceKind,
        bool isPrimary,
        double confidence,
        string evidence,
        string createdAtUtc)
    {
        string? lookupKey = ConvertHeuristics.IdentityLookupKey(kind, value);
        if (lookupKey is null)
        {
            return;
        }

        string dictKey = $"{kind}:{lookupKey}";
        if (contact.Identities.TryGetValue(dictKey, out var existing))
        {
            existing.IsPrimary |= isPrimary;
            existing.Confidence = Math.Max(existing.Confidence, confidence);
            return;
        }

        contact.Identities[dictKey] = new MutableIdentity
        {
            Id = Guid.NewGuid().ToString("N"),
            ContactId = contact.Id,
            Kind = kind,
            Value = ConvertHeuristics.NormalizeWhitespace(value),
            SourceKind = sourceKind,
            IsPrimary = isPrimary,
            Confidence = confidence,
            Evidence = evidence,
            CreatedAtUtc = createdAtUtc,
        };
    }

    private sealed class MutableContact
    {
        public required string Id { get; init; }

        public required string ProcessingState { get; init; }

        public required string SourceKind { get; init; }

        public required string DisplayName { get; set; }

        public string? GivenName { get; init; }

        public string? FamilyName { get; init; }

        public string? PrimaryCompany { get; set; }

        public string? PrimaryTitle { get; set; }

        public string? Category { get; set; }

        public string? Notes { get; init; }

        public required string CreatedAtUtc { get; init; }

        public required string UpdatedAtUtc { get; set; }

        public Dictionary<string, MutableIdentity> Identities { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>
        /// Materializes the mutable contact aggregate into the immutable derived record shape.
        /// </summary>
        public ContactRecordWithIdentities ToRecord() =>
            ContactRecordWithIdentities.Create(
                new ContactRecord(
                    Id,
                    ProcessingState,
                    SourceKind,
                    DisplayName,
                    GivenName,
                    FamilyName,
                    PrimaryCompany,
                    PrimaryTitle,
                    Category,
                    null,
                    null,
                    null,
                    Notes,
                    CreatedAtUtc,
                    UpdatedAtUtc),
                Identities.Values
                    .Select(
                        identity => new ContactIdentityRecord(
                            identity.Id,
                            identity.ContactId,
                            identity.Kind,
                            identity.Value,
                            identity.SourceKind,
                            identity.IsPrimary,
                            identity.Confidence,
                            identity.Evidence,
                            identity.CreatedAtUtc))
                    .ToArray());
    }

    private sealed class MutableIdentity
    {
        public required string Id { get; init; }

        public required string ContactId { get; init; }

        public required string Kind { get; init; }

        public required string Value { get; init; }

        public required string SourceKind { get; init; }

        public required bool IsPrimary { get; set; }

        public required double Confidence { get; set; }

        public required string Evidence { get; init; }

        public required string CreatedAtUtc { get; init; }
    }
}
