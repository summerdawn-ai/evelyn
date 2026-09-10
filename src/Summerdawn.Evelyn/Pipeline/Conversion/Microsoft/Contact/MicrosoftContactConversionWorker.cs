using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Raw;

using static Summerdawn.Evelyn.StringHelper;
namespace Summerdawn.Evelyn.Pipeline.Conversion;


/// <summary>
/// Loads raw Microsoft contacts and upserts their deterministic derived contact state.
/// </summary>
public sealed class MicrosoftContactConversionWorker(IEvelynRawRepository rawRepository, EvelynDerivedDbContext dbContext, MicrosoftContactConversionProcessor contactConversionProcessor,
    ILogger<MicrosoftContactConversionWorker> logger)
{
    public async Task<(int SourceContactCount, int CreatedContactCount, int UpdatedContactCount, int SkippedContactCount, int SourceNoteCount)> RunAsync(
        CancellationToken cancellationToken = default)
    {
        var contacts = await rawRepository.LoadContactsAsync(cancellationToken);
        logger.LogInformation("Processing {ContactCount} raw Microsoft contacts.", contacts.Count);

        var convertedContacts = contactConversionProcessor.ConvertContacts(contacts);
        var existingContacts = await dbContext.Contacts
            .Where(contact => contact.SourceKind == DataSourceKind.MicrosoftContact)
            .Include(contact => contact.Identities)
            .Include(contact => contact.Notes)
            .Include(contact => contact.Attributes)
            .ToListAsync(cancellationToken);

        var existingBySourceReference = existingContacts
            .Where(contact => !string.IsNullOrWhiteSpace(contact.SourceReference))
            .GroupBy(contact => contact.SourceReference!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
        var existingByMicrosoftContactId = existingContacts
            .SelectMany(
                contact => contact.Identities
                    .Where(identity => identity.Type == ContactIdentityType.MicrosoftContactId && !string.IsNullOrWhiteSpace(identity.Value))
                    .Select(identity => new { Value = identity.Value!, Contact = contact }))
            .GroupBy(item => item.Value, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.First().Contact, StringComparer.Ordinal);
        var normalizationTargets = new List<MicrosoftEmailNormalizationTarget>();

        int createdCount = 0;
        int updatedCount = 0;
        int skippedCount = 0;

        // Each converted contact carries the full deterministic Microsoft-owned shape, so matching decides whether to insert, replace, or skip that whole aggregate.
        foreach (var converted in convertedContacts)
        {
            var existing = FindExistingContact(converted, existingBySourceReference, existingByMicrosoftContactId);
            if (existing is null)
            {
                await dbContext.Contacts.AddAsync(converted, cancellationToken);
                AddNormalizationTarget(normalizationTargets, converted, GetMicrosoftEmailValues(converted));
                createdCount++;
                continue;
            }

            // A missing incoming change key is treated as a required refresh so any stale stored version is cleared instead of being preserved indefinitely.
            bool shouldUpdate = string.IsNullOrWhiteSpace(converted.SourceVersion)
                || SourceVersionDecider.ShouldReplace(existing.SourceVersion, converted.SourceVersion);
            if (!shouldUpdate)
            {
                skippedCount++;
                continue;
            }

            var newEmailAddresses = UpdateContact(existing, converted);
            AddNormalizationTarget(normalizationTargets, existing, newEmailAddresses);
            updatedCount++;
        }

        await NormalizeInteractionParticipantOwnershipAsync(normalizationTargets, cancellationToken);
        await dbContext.SaveChangesAsync(cancellationToken);
        dbContext.ChangeTracker.Clear();

        int sourceNoteCount = convertedContacts.Sum(contact => contact.Notes.Count);
        logger.LogInformation(
            "Finished Microsoft contact conversion: created {CreatedCount}, updated {UpdatedCount}, skipped {SkippedCount}, source notes {SourceNoteCount}.",
            createdCount,
            updatedCount,
            skippedCount,
            sourceNoteCount);

        return (contacts.Count, createdCount, updatedCount, skippedCount, sourceNoteCount);
    }

    /// <summary>
    /// Finds the persisted contact that owns this Microsoft-source aggregate when one already exists.
    /// </summary>
    private static ContactEntity? FindExistingContact(ContactEntity converted, IReadOnlyDictionary<string, ContactEntity> existingBySourceReference,
        IReadOnlyDictionary<string, ContactEntity> existingByMicrosoftContactId)
    {
        if (!string.IsNullOrWhiteSpace(converted.SourceReference)
            && existingBySourceReference.TryGetValue(converted.SourceReference, out var existingByReference))
        {
            return existingByReference;
        }

        string? microsoftContactId = converted.Identities
            .FirstOrDefault(identity => identity.Type == ContactIdentityType.MicrosoftContactId)
            ?.Value;
        return microsoftContactId is not null && existingByMicrosoftContactId.TryGetValue(microsoftContactId, out var existingByIdentity)
            ? existingByIdentity
            : null;
    }

    /// <summary>
    /// Updates the contact-owned deterministic shape while preserving refinement-owned output.
    /// </summary>
    private IReadOnlyList<string> UpdateContact(ContactEntity existing, ContactEntity converted)
    {
        existing.DisplayName = converted.DisplayName;
        existing.GivenName = converted.GivenName;
        existing.FamilyName = converted.FamilyName;
        existing.PrimaryCompany = converted.PrimaryCompany;
        existing.PrimaryTitle = converted.PrimaryTitle;
        existing.NeedsEnrichment = true;
        existing.SourceMethod = converted.SourceMethod;
        existing.SourceKind = converted.SourceKind;
        existing.SourceConfidence = converted.SourceConfidence;
        existing.SourceEvidence = converted.SourceEvidence;
        existing.SourceReference = converted.SourceReference;
        existing.SourceVersion = converted.SourceVersion;

        var newEmailAddresses = SyncIdentities(existing, converted.Identities);
        SyncNotes(existing, converted.Notes);
        SyncAttributes(existing, converted.Attributes);
        return newEmailAddresses;
    }

    /// <summary>
    /// Synchronizes Microsoft-owned identities to the latest desired state.
    /// </summary>
    private IReadOnlyList<string> SyncIdentities(ContactEntity existing, ICollection<ContactIdentityEntity> desiredIdentities)
    {
        var existingByKey = existing.Identities
            .Where(identity => identity.SourceKind == DataSourceKind.MicrosoftContact && identity.SourceMethod == DataSourceMethod.Deterministic)
            .GroupBy(BuildIdentityKey)
            .ToDictionary(group => group.Key, group => group.OrderBy(identity => identity.CreatedUtc).ToList(), StringComparer.Ordinal);
        var newEmailAddresses = new List<string>();

        // Reconcile to the exact deterministic Microsoft-owned identity set: update matching rows, add new ones, and delete stale ones that no longer exist upstream.
        foreach (var desired in desiredIdentities)
        {
            string key = BuildIdentityKey(desired);
            if (existingByKey.TryGetValue(key, out var matching))
            {
                UpdateIdentity(matching[0], desired);
                foreach (var duplicate in matching.Skip(1))
                {
                    dbContext.ContactIdentities.Remove(duplicate);
                }

                existingByKey.Remove(key);
                continue;
            }

            desired.ContactId = existing.Id;
            existing.Identities.Add(desired);
            if (desired.Type == ContactIdentityType.EmailAddress && !string.IsNullOrWhiteSpace(desired.Value))
            {
                newEmailAddresses.Add(desired.Value);
            }
        }

        foreach (var stale in existingByKey.SelectMany(group => group.Value))
        {
            dbContext.ContactIdentities.Remove(stale);
        }

        return newEmailAddresses;
    }

    /// <summary>
    /// Synchronizes Microsoft-owned notes to the latest desired state.
    /// </summary>
    private void SyncNotes(ContactEntity existing, ICollection<ContactNoteEntity> desiredNotes)
    {
        var existingByKey = existing.Notes
            .Where(note => note.SourceKind == DataSourceKind.MicrosoftContact && note.SourceMethod == DataSourceMethod.Deterministic)
            .GroupBy(BuildContactNoteKey)
            .ToDictionary(group => group.Key, group => group.OrderBy(note => note.CreatedUtc).ToList(), StringComparer.OrdinalIgnoreCase);

        // Imported Microsoft notes are desired-state synced because conversion owns the whole imported-note projection for this source kind.
        foreach (var desired in desiredNotes)
        {
            string key = BuildContactNoteKey(desired);
            if (existingByKey.TryGetValue(key, out var matching))
            {
                UpdateContactNote(matching[0], desired);
                foreach (var duplicate in matching.Skip(1))
                {
                    dbContext.ContactNotes.Remove(duplicate);
                }

                existingByKey.Remove(key);
                continue;
            }

            desired.ContactId = existing.Id;
            existing.Notes.Add(desired);
        }

        foreach (var stale in existingByKey.SelectMany(group => group.Value))
        {
            dbContext.ContactNotes.Remove(stale);
        }
    }

    /// <summary>
    /// Synchronizes deterministic contact attributes to the latest desired state.
    /// </summary>
    private void SyncAttributes(ContactEntity existing, ICollection<ContactAttributeEntity> desiredAttributes)
    {
        var existingByKey = existing.Attributes
            .Where(attribute => attribute.SourceKind == DataSourceKind.MicrosoftContact && attribute.SourceMethod == DataSourceMethod.Deterministic)
            .GroupBy(BuildContactAttributeKey)
            .ToDictionary(group => group.Key, group => group.OrderBy(attribute => attribute.CreatedUtc).ToList(), StringComparer.OrdinalIgnoreCase);

        // Attribute sync follows the same desired-state contract even though Microsoft does not currently emit many deterministic attributes yet.
        foreach (var desired in desiredAttributes)
        {
            string key = BuildContactAttributeKey(desired);
            if (existingByKey.TryGetValue(key, out var matching))
            {
                UpdateContactAttribute(matching[0], desired);
                foreach (var duplicate in matching.Skip(1))
                {
                    dbContext.ContactAttributes.Remove(duplicate);
                }

                existingByKey.Remove(key);
                continue;
            }

            desired.ContactId = existing.Id;
            existing.Attributes.Add(desired);
        }

        foreach (var stale in existingByKey.SelectMany(group => group.Value))
        {
            dbContext.ContactAttributes.Remove(stale);
        }
    }

    private static void UpdateIdentity(ContactIdentityEntity existing, ContactIdentityEntity desired)
    {
        existing.DisplayName = desired.DisplayName;
        existing.Type = desired.Type;
        existing.Value = desired.Value;
        existing.SourceCreatedUtc = desired.SourceCreatedUtc;
        existing.SourceMethod = desired.SourceMethod;
        existing.SourceKind = desired.SourceKind;
        existing.SourceConfidence = desired.SourceConfidence;
        existing.SourceEvidence = desired.SourceEvidence;
        existing.SourceReference = desired.SourceReference;
        existing.SourceVersion = desired.SourceVersion;
    }

    private static void UpdateContactNote(ContactNoteEntity existing, ContactNoteEntity desired)
    {
        existing.Type = desired.Type;
        existing.Text = desired.Text;
        existing.SourceMethod = desired.SourceMethod;
        existing.SourceKind = desired.SourceKind;
        existing.SourceConfidence = desired.SourceConfidence;
        existing.SourceEvidence = desired.SourceEvidence;
    }

    private static void UpdateContactAttribute(ContactAttributeEntity existing, ContactAttributeEntity desired)
    {
        existing.Type = desired.Type;
        existing.Value = desired.Value;
        existing.Relation = desired.Relation;
        existing.Stability = desired.Stability;
        existing.SourceMethod = desired.SourceMethod;
        existing.SourceKind = desired.SourceKind;
        existing.SourceConfidence = desired.SourceConfidence;
        existing.SourceEvidence = desired.SourceEvidence;
    }

    /// <summary>
    /// Reassigns matching interaction-participant identities to touched Microsoft contacts and deletes any non-Microsoft promoted contact they were attached to.
    /// </summary>
    private async Task NormalizeInteractionParticipantOwnershipAsync(IReadOnlyCollection<MicrosoftEmailNormalizationTarget> targets, CancellationToken cancellationToken)
    {
        string[] emailValues = targets
            .SelectMany(target => target.EmailAddresses)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (emailValues.Length == 0)
        {
            return;
        }

        var matchingParticipantIdentities = await dbContext.ContactIdentities
            .Include(identity => identity.Contact)
            .ThenInclude(contact => contact!.Identities)
            .Include(identity => identity.Contact)
            .ThenInclude(contact => contact!.Notes)
            .Include(identity => identity.Contact)
            .ThenInclude(contact => contact!.Attributes)
            .Where(identity => identity.Type == ContactIdentityType.InteractionParticipant && identity.Value != null && emailValues.Contains(identity.Value))
            .OrderBy(identity => identity.CreatedUtc)
            .ThenBy(identity => identity.Id)
            .ToListAsync(cancellationToken);
        var identitiesByEmail = matchingParticipantIdentities
            .GroupBy(identity => identity.Value!, StringComparer.Ordinal)
            .ToDictionary(group => group.Key, group => group.ToArray(), StringComparer.Ordinal);

        foreach (var target in targets)
        {
            foreach (string emailAddress in target.EmailAddresses)
            {
                if (!identitiesByEmail.TryGetValue(emailAddress, out var identities))
                {
                    continue;
                }

                foreach (var identity in identities)
                {
                    if (string.Equals(identity.ContactId, target.Contact.Id, StringComparison.Ordinal))
                    {
                        continue;
                    }

                    if (identity.ContactId is null)
                    {
                        AttachIdentityToContact(target.Contact, identity);
                        continue;
                    }

                    var losingContact = identity.Contact
                        ?? throw new InvalidOperationException(
                            $"Interaction participant identity '{identity.Id}' had ContactId '{identity.ContactId}' but no tracked contact was loaded.");
                    if (HasMicrosoftIdentity(losingContact))
                    {
                        continue;
                    }

                    MergePromotedContactIntoMicrosoftContact(target.Contact, losingContact, emailAddress);
                }
            }
        }
    }

    /// <summary>
    /// Adds one touched Microsoft contact plus its newly introduced email addresses to the post-upsert normalization scope.
    /// </summary>
    private static void AddNormalizationTarget(List<MicrosoftEmailNormalizationTarget> targets, ContactEntity contact, IEnumerable<string> emailAddresses)
    {
        string[] normalizedEmails = emailAddresses
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Select(NormalizeComparisonValue)
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        if (normalizedEmails.Length == 0)
        {
            return;
        }

        targets.Add(new MicrosoftEmailNormalizationTarget(contact, normalizedEmails));
    }

    /// <summary>
    /// Reads the deterministic Microsoft-owned email identities currently attached to one converted contact aggregate.
    /// </summary>
    private static IEnumerable<string> GetMicrosoftEmailValues(ContactEntity contact) =>
        contact.Identities
            .Where(identity => identity.Type == ContactIdentityType.EmailAddress && !string.IsNullOrWhiteSpace(identity.Value))
            .Select(identity => identity.Value!);

    /// <summary>
    /// Determines whether one contact already has a Microsoft-backed identity and therefore must not be merged away.
    /// </summary>
    private static bool HasMicrosoftIdentity(ContactEntity contact) =>
        contact.Identities.Any(identity => identity.Type == ContactIdentityType.MicrosoftContactId);

    /// <summary>
    /// Reassigns one interaction-derived identity to the surviving Microsoft contact.
    /// </summary>
    private static void AttachIdentityToContact(ContactEntity contact, ContactIdentityEntity identity)
    {
        if (identity.Contact is not null && !ReferenceEquals(identity.Contact, contact))
        {
            identity.Contact.Identities.Remove(identity);
        }

        identity.ContactId = contact.Id;
        identity.Contact = contact;
        if (!contact.Identities.Contains(identity))
        {
            contact.Identities.Add(identity);
        }
    }

    /// <summary>
    /// Moves all identities off one non-Microsoft promoted contact, discards its notes and attributes, and deletes the losing contact.
    /// </summary>
    private void MergePromotedContactIntoMicrosoftContact(ContactEntity survivor, ContactEntity losingContact, string emailAddress)
    {
        foreach (var identity in losingContact.Identities.ToArray())
        {
            AttachIdentityToContact(survivor, identity);
        }

        // Discard notes and attributes from the promoted contact because Microsoft conversion only normalizes identity ownership here.
        // Enrichment and rollup rebuild the surviving contact's derived state after this merge.
        foreach (var note in losingContact.Notes.ToArray())
        {
            losingContact.Notes.Remove(note);
            dbContext.ContactNotes.Remove(note);
        }

        foreach (var attribute in losingContact.Attributes.ToArray())
        {
            losingContact.Attributes.Remove(attribute);
            dbContext.ContactAttributes.Remove(attribute);
        }

        survivor.SourceEvidence = AppendMergedContactEvidence(survivor.SourceEvidence, losingContact, emailAddress);
        dbContext.Contacts.Remove(losingContact);
    }

    /// <summary>
    /// Appends one deterministic merge explanation to the surviving Microsoft contact.
    /// </summary>
    private static string AppendMergedContactEvidence(string? existingEvidence, ContactEntity losingContact, string emailAddress)
    {
        string mergeEvidence =
            $" Absorbed non-Microsoft contact '{losingContact.Id}' during Microsoft conversion because interaction participant email '{emailAddress}' matched.";
        return string.IsNullOrWhiteSpace(existingEvidence)
            ? mergeEvidence.TrimStart()
            : $"{existingEvidence.TrimEnd()}{mergeEvidence}";
    }

    private static string BuildIdentityKey(ContactIdentityEntity identity) =>
        !string.IsNullOrWhiteSpace(identity.SourceReference)
            ? identity.SourceReference
            : $"{identity.Type}|{NormalizeComparisonValue(identity.Value)}|{NormalizeComparisonValue(identity.DisplayName)}";

    private static string BuildContactNoteKey(ContactNoteEntity note) => $"{note.Type}|{NormalizeComparisonValue(note.Text)}";

    private static string BuildContactAttributeKey(ContactAttributeEntity attribute) =>
        $"{attribute.Type}|{NormalizeComparisonValue(attribute.Relation)}|{NormalizeComparisonValue(attribute.Value)}";

    private static string NormalizeComparisonValue(string? value) =>
        (NormalizeWhitespace(value) ?? string.Empty).ToLowerInvariant();

    private sealed record MicrosoftEmailNormalizationTarget(ContactEntity Contact, IReadOnlyList<string> EmailAddresses);
}
