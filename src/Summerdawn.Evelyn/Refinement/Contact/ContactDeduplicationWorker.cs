using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Deduplicates one contact candidate by skipping unresolved interaction evidence, deleting throwaway candidates, or applying an agent-backed merge/promote/delete decision.
/// </summary>
public sealed class ContactDeduplicationWorker(EvelynDerivedDbContext dbContext, IContactDeduplicator deduplicator, ILogger<ContactDeduplicationWorker> logger)
{
    /// <summary>
    /// Loads, reviews, and mutates one contact-deduplication work item.
    /// </summary>
    public async Task<ContactDeduplicationWorkResult> RunAsync(string contactId, CancellationToken cancellationToken = default)
    {
        var contact = await dbContext.Contacts
            .Include(candidate => candidate.Identities)
            .Include(candidate => candidate.Attributes)
            .Include(candidate => candidate.Notes)
            .Include(candidate => candidate.Participations)
            .ThenInclude(participation => participation.Interaction)
            .SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken);
        if (contact is null)
        {
            logger.LogDebug("Contact {ContactId} no longer exists for deduplication.", contactId);
            return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Skipped, null);
        }

        try
        {
            // Skip anything that still depends on interaction enrichment so dedup only sees stable evidence.
            if (contact.Participations.Any(participation => participation.Interaction.NeedsEnrichment))
            {
                logger.LogInformation("Skipped contact {Contact} because one or more interactions still need enrichment.", contact.ToDisplayString());
                return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Skipped, contact.Id);
            }

            // Contacts with no visible interaction evidence are just provisional scaffolding and can be removed.
            if (contact.Participations.Count == 0 || contact.Participations.All(participation => participation.Interaction.IsConfidential || participation.Interaction.IsIrrelevant))
            {
                await DeleteCandidateAsync(contact, cancellationToken);
                logger.LogInformation("Deleted contact {Contact} because it had no visible interactions.", contact.ToDisplayString());
                return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Deleted, null);
            }

            var possibleMatches = await LoadPossibleMatchesAsync(contact, cancellationToken);
            var decision = await deduplicator.DeduplicateAsync(BuildContext(contact, possibleMatches), cancellationToken);

            return decision.Action switch
            {
                ContactDeduplicationAction.Merge => await MergeAsync(contact, possibleMatches, decision, cancellationToken),
                ContactDeduplicationAction.Promote => await PromoteAsync(contact, decision, cancellationToken),
                ContactDeduplicationAction.Delete => await DeleteAsync(contact, decision, cancellationToken),
                _ => throw new InvalidOperationException($"Unsupported deduplication action '{decision.Action}'."),
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to deduplicate contact {Contact}", contact.ToDisplayString());
            return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Error, contact.Id);
        }
    }

    /// <summary>
    /// Loads the bounded set of possible existing matches for one contact candidate.
    /// </summary>
    private async Task<List<ContactEntity>> LoadPossibleMatchesAsync(ContactEntity candidate, CancellationToken cancellationToken)
    {
        var allContacts = await dbContext.Contacts
            .AsNoTracking()
            .Include(contact => contact.Identities)
            .Include(contact => contact.Attributes)
            .Include(contact => contact.Notes)
            .Include(contact => contact.Participations)
            .ThenInclude(participation => participation.Interaction)
            .Where(contact => contact.Id != candidate.Id)
            .OrderBy(contact => contact.Id)
            .ToListAsync(cancellationToken);
        var lookup = ContactLookupIndex.Create(allContacts);
        var candidateIds = new HashSet<string>(StringComparer.Ordinal);

        foreach (var identity in candidate.Identities)
        {
            string? lookupKey = ConversionHeuristics.IdentityLookupKey(identity.Type, identity.Value);
            if (lookupKey is not null && lookup.IdentityIndex.TryGetValue((identity.Type, lookupKey), out string? contactId))
            {
                candidateIds.Add(contactId);
            }
        }

        foreach (string key in ConversionHeuristics.NameKeys(candidate.DisplayName, $"{candidate.GivenName ?? string.Empty} {candidate.FamilyName ?? string.Empty}"))
        {
            if (lookup.NameIndex.TryGetValue(key, out var matches))
            {
                candidateIds.UnionWith(matches);
            }
        }

        foreach (var contact in allContacts)
        {
            if (SharesFamilyNameAndFirstInitial(candidate, contact))
            {
                candidateIds.Add(contact.Id);
            }
        }

        return allContacts
            .Where(contact => candidateIds.Contains(contact.Id))
            .OrderBy(contact => contact.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ThenBy(contact => contact.Id, StringComparer.Ordinal)
            .ToList();
    }

    /// <summary>
    /// Builds the agent context from the candidate and its possible matches.
    /// </summary>
    private static ContactDeduplicationContext BuildContext(ContactEntity candidate, IReadOnlyList<ContactEntity> possibleMatches)
    {
        var candidateInteractions = candidate.Participations
            .Select(participation => participation.Interaction)
            .Where(IsVisibleInteraction)
            .DistinctBy(interaction => interaction.Id)
            .OrderByDescending(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc ?? string.Empty, StringComparer.Ordinal)
            .ToArray();
        var matchInteractions = possibleMatches.ToDictionary(
            contact => contact.Id,
            contact => (IReadOnlyList<InteractionEntity>)contact.Participations
                .Select(participation => participation.Interaction)
                .Where(IsVisibleInteraction)
                .DistinctBy(interaction => interaction.Id)
                .OrderByDescending(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc ?? string.Empty, StringComparer.Ordinal)
                .ToArray(),
            StringComparer.Ordinal);

        return new ContactDeduplicationContext(candidate, candidateInteractions, possibleMatches, matchInteractions);
    }

    /// <summary>
    /// Merges the candidate contact into the chosen target and schedules the target for follow-up review.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> MergeAsync(ContactEntity candidate, IReadOnlyList<ContactEntity> possibleMatches, ContactDeduplicationDecision decision,
        CancellationToken cancellationToken)
    {
        if (decision.TargetContactId is null)
        {
            throw new InvalidOperationException($"Contact '{candidate.Id}' cannot merge without a target contact id.");
        }

        var targetSnapshot = possibleMatches.SingleOrDefault(contact => contact.Id == decision.TargetContactId)
            ?? throw new InvalidOperationException(
                $"Contact '{candidate.Id}' received an invalid merge target '{decision.TargetContactId}'.");

        var target = await dbContext.Contacts
            .Include(contact => contact.Identities)
            .Include(contact => contact.Attributes)
            .Include(contact => contact.Notes)
            .Include(contact => contact.Participations)
            .ThenInclude(participation => participation.Interaction)
            .SingleAsync(contact => contact.Id == decision.TargetContactId, cancellationToken);

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        ApplyCanonicalNames(target, decision);
        MergeIdentities(candidate, target);
        MergeNotes(candidate, target);
        MergeAttributes(candidate, target);
        MergeParticipations(candidate, target);

        target.NeedsDeduplication = true;
        target.NeedsRollup = true;

        dbContext.Contacts.Remove(candidate);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Merged contact {Candidate} into {Target}. Reason: {Reason}", candidate.ToDisplayString(), targetSnapshot.ToDisplayString(), decision.Reason);
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Merged, target.Id);
    }

    /// <summary>
    /// Promotes the candidate contact to a canonical surviving contact.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> PromoteAsync(ContactEntity contact, ContactDeduplicationDecision decision, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        ApplyCanonicalNames(contact, decision);
        contact.NeedsDeduplication = false;
        if (contact.Participations.Select(participation => participation.Interaction).Any(IsVisibleInteraction))
        {
            contact.NeedsRollup = true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Promoted contact {Contact}. Reason: {Reason}", contact.ToDisplayString(), decision.Reason);
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Promoted, contact.Id);
    }

    /// <summary>
    /// Deletes the candidate contact after an explicit agent decision.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> DeleteAsync(ContactEntity contact, ContactDeduplicationDecision decision, CancellationToken cancellationToken)
    {
        await DeleteCandidateAsync(contact, cancellationToken);
        logger.LogInformation("Deleted contact {Contact}. Reason: {Reason}", contact.ToDisplayString(), decision.Reason);
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Deleted, null);
    }

    /// <summary>
    /// Deletes the candidate and its owned rows in one transaction.
    /// </summary>
    private async Task DeleteCandidateAsync(ContactEntity contact, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        dbContext.Participations.RemoveRange(contact.Participations);
        dbContext.ContactAttributes.RemoveRange(contact.Attributes);
        dbContext.ContactNotes.RemoveRange(contact.Notes);
        dbContext.ContactIdentities.RemoveRange(contact.Identities);
        dbContext.Contacts.Remove(contact);
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Applies the agent-suggested canonical name fields when they are present.
    /// </summary>
    private static void ApplyCanonicalNames(ContactEntity contact, ContactDeduplicationDecision decision)
    {
        if (!string.IsNullOrWhiteSpace(decision.DisplayName))
        {
            contact.DisplayName = decision.DisplayName.Trim();
        }

        if (decision.GivenName is not null)
        {
            contact.GivenName = decision.GivenName;
        }

        if (decision.FamilyName is not null)
        {
            contact.FamilyName = decision.FamilyName;
        }
    }

    /// <summary>
    /// Reparents unique identities and collapses duplicates onto the target contact.
    /// </summary>
    private void MergeIdentities(ContactEntity source, ContactEntity target)
    {
        var targetByKey = target.Identities
            .Select(identity => new
            {
                Identity = identity,
                Key = BuildIdentityKey(identity),
            })
            .Where(item => item.Key is not null)
            .ToDictionary(item => item.Key!, item => item.Identity, StringComparer.OrdinalIgnoreCase);

        foreach (var identity in source.Identities.ToArray())
        {
            string? key = BuildIdentityKey(identity);
            if (key is not null && targetByKey.TryGetValue(key, out var existing))
            {
                existing.IsPrimary |= identity.IsPrimary;
                existing.SourceConfidence = Math.Max(existing.SourceConfidence ?? 0, identity.SourceConfidence ?? 0);
                dbContext.ContactIdentities.Remove(identity);
                continue;
            }

            identity.ContactId = target.Id;
            identity.Contact = target;
            if (key is not null)
            {
                targetByKey[key] = identity;
            }
        }
    }

    /// <summary>
    /// Reparents unique notes and drops exact duplicates already owned by the target.
    /// </summary>
    private void MergeNotes(ContactEntity source, ContactEntity target)
    {
        var existingKeys = target.Notes
            .Select(BuildNoteKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var note in source.Notes.ToArray())
        {
            string key = BuildNoteKey(note);
            if (existingKeys.Contains(key))
            {
                dbContext.ContactNotes.Remove(note);
                continue;
            }

            note.ContactId = target.Id;
            note.Contact = target;
            existingKeys.Add(key);
        }
    }

    /// <summary>
    /// Reparents unique attributes and drops exact duplicates already owned by the target.
    /// </summary>
    private void MergeAttributes(ContactEntity source, ContactEntity target)
    {
        var existingKeys = target.Attributes
            .Select(BuildAttributeKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var attribute in source.Attributes.ToArray())
        {
            string key = BuildAttributeKey(attribute);
            if (existingKeys.Contains(key))
            {
                dbContext.ContactAttributes.Remove(attribute);
                continue;
            }

            attribute.ContactId = target.Id;
            attribute.Contact = target;
            existingKeys.Add(key);
        }
    }

    /// <summary>
    /// Reparents unique interaction links and drops duplicates that would point to the same interaction on the target.
    /// </summary>
    private void MergeParticipations(ContactEntity source, ContactEntity target)
    {
        var existingKeys = target.Participations
            .Select(participation => BuildParticipationKey(participation.InteractionId, participation.SourceMethod))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var participation in source.Participations.ToArray())
        {
            string key = BuildParticipationKey(participation.InteractionId, participation.SourceMethod);
            if (existingKeys.Contains(key))
            {
                dbContext.Participations.Remove(participation);
                continue;
            }

            participation.ContactId = target.Id;
            participation.Contact = target;
            existingKeys.Add(key);
        }
    }

    /// <summary>
    /// Determines whether an interaction is visible enough to count toward surviving contact evidence.
    /// </summary>
    private static bool IsVisibleInteraction(InteractionEntity interaction) =>
        !interaction.NeedsEnrichment && !interaction.IsConfidential && !interaction.IsIrrelevant;

    /// <summary>
    /// Builds the normalized deduplication key for one identity.
    /// </summary>
    private static string? BuildIdentityKey(ContactIdentityEntity identity)
    {
        string? lookupKey = ConversionHeuristics.IdentityLookupKey(identity.Type, identity.Value);
        return lookupKey is null ? null : $"{identity.Type}:{lookupKey}";
    }

    /// <summary>
    /// Builds the duplicate-suppression key for one note.
    /// </summary>
    private static string BuildNoteKey(ContactNoteEntity note) =>
        $"{note.Type}|{note.SourceKind}|{note.SourceMethod}|{note.ObservedUtc:O}|{ConversionHeuristics.NormalizeWhitespace(note.Text)}";

    /// <summary>
    /// Builds the duplicate-suppression key for one attribute.
    /// </summary>
    private static string BuildAttributeKey(ContactAttributeEntity attribute) =>
        $"{attribute.Type}|{attribute.SourceKind}|{attribute.SourceMethod}|{attribute.Stability}|{attribute.ObservedUtc:O}|{attribute.Relation}|{attribute.Value}";

    /// <summary>
    /// Builds the duplicate-suppression key for one participation.
    /// </summary>
    private static string BuildParticipationKey(string interactionId, DataSourceMethod sourceMethod) =>
        $"{interactionId}|{sourceMethod}";

    /// <summary>
    /// Determines whether two contacts share a family name and compatible first initial, which is common for provisional interaction-derived candidates.
    /// </summary>
    private static bool SharesFamilyNameAndFirstInitial(ContactEntity left, ContactEntity right)
    {
        var (leftGivenName, leftFamilyName) = GetNameParts(left);
        var (rightGivenName, rightFamilyName) = GetNameParts(right);
        if (leftGivenName is null || leftFamilyName is null || rightGivenName is null || rightFamilyName is null)
        {
            return false;
        }

        return string.Equals(leftFamilyName, rightFamilyName, StringComparison.OrdinalIgnoreCase) &&
            leftGivenName[0] == rightGivenName[0];
    }

    /// <summary>
    /// Extracts normalized given/family name parts either from explicit fields or from the display name.
    /// </summary>
    private static (string? GivenName, string? FamilyName) GetNameParts(ContactEntity contact)
    {
        string? givenName = ConversionHeuristics.BestNonEmpty(contact.GivenName);
        string? familyName = ConversionHeuristics.BestNonEmpty(contact.FamilyName);
        if (!string.IsNullOrWhiteSpace(givenName) && !string.IsNullOrWhiteSpace(familyName))
        {
            return (ConversionHeuristics.NormalizeName(givenName), ConversionHeuristics.NormalizeName(familyName));
        }

        var split = ConversionHeuristics.SplitDisplayName(contact.DisplayName);
        string normalizedGivenName = ConversionHeuristics.NormalizeName(split.GivenName);
        string normalizedFamilyName = ConversionHeuristics.NormalizeName(split.FamilyName);
        return normalizedGivenName.Length == 0 || normalizedFamilyName.Length == 0 ? (null, null) : (normalizedGivenName, normalizedFamilyName);
    }

    /// <summary>
    /// Represents the worker outcome for one contact-deduplication review.
    /// </summary>
    public sealed record ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus Status, string? NextContactId);

    /// <summary>
    /// Specifies the worker outcome for one contact-deduplication review.
    /// </summary>
    public enum ContactDeduplicationWorkStatus
    {
        /// <summary>
        /// Indicates that the contact was promoted to a canonical surviving contact.
        /// </summary>
        Promoted,

        /// <summary>
        /// Indicates that the contact was merged into another contact.
        /// </summary>
        Merged,

        /// <summary>
        /// Indicates that the contact was deleted.
        /// </summary>
        Deleted,

        /// <summary>
        /// Indicates that the contact could not yet be reviewed.
        /// </summary>
        Skipped,

        /// <summary>
        /// Indicates that the contact-deduplication work item failed.
        /// </summary>
        Error,
    }
}
