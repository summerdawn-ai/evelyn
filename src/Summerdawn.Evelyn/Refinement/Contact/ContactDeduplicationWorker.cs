using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Deduplicates one unresolved identity by skipping unstable interaction evidence and then applying an agent-backed attach/promote/delete decision.
/// </summary>
public sealed class ContactDeduplicationWorker(EvelynDerivedDbContext dbContext, IContactDeduplicator deduplicator, ILogger<ContactDeduplicationWorker> logger)
{
    /// <summary>
    /// Loads, reviews, and mutates one contact-deduplication work item.
    /// </summary>
    public async Task<ContactDeduplicationWorkResult> RunAsync(string identityId, CancellationToken cancellationToken = default)
    {
        var identity = await dbContext.ContactIdentities
            .Include(candidate => candidate.Participations)
            .ThenInclude(participation => participation.Interaction)
            .SingleOrDefaultAsync(candidate => candidate.Id == identityId, cancellationToken);
        if (identity is null)
        {
            logger.LogDebug("Identity {IdentityId} no longer exists for deduplication.", identityId);
            return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Skipped, null);
        }

        if (!string.IsNullOrWhiteSpace(identity.ContactId))
        {
            logger.LogDebug("Identity {Identity} is already attached to contact {ContactId}.", identity.ToDisplayString(), identity.ContactId);
            return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Skipped, identity.ContactId);
        }

        try
        {
            if (identity.Participations.Any(participation => participation.Interaction.NeedsEnrichment))
            {
                logger.LogInformation("Skipped identity {Identity} because one or more interactions still need enrichment.", identity.ToDisplayString());
                return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Skipped, null);
            }

            var context = BuildContext(identity);
            var decision = await deduplicator.DeduplicateAsync(context, cancellationToken);
            EnsureDeleteIsAllowed(identity, decision);
            return decision.Action switch
            {
                ContactDeduplicationAction.Attach => await AttachAsync(identity, decision, cancellationToken),
                ContactDeduplicationAction.Promote => await PromoteAsync(identity, decision, cancellationToken),
                ContactDeduplicationAction.Delete => await DeleteAsync(identity, decision, cancellationToken),
                _ => throw new InvalidOperationException($"Unsupported deduplication action '{decision.Action}'."),
            };
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to deduplicate identity {Identity}", identity.ToDisplayString());
            return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Error, null);
        }
    }

    /// <summary>
    /// Builds the agent context from the unresolved identity and its visible interaction evidence.
    /// </summary>
    private static ContactDeduplicationContext BuildContext(ContactIdentityEntity candidateIdentity)
    {
        var candidateInteractions = candidateIdentity.Participations
            .Select(participation => participation.Interaction)
            .Where(IsVisibleInteraction)
            .DistinctBy(interaction => interaction.Id)
            .OrderByDescending(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc ?? string.Empty, StringComparer.Ordinal)
            .ToArray();
        return new ContactDeduplicationContext(candidateIdentity, candidateInteractions);
    }

    /// <summary>
    /// Rejects protected delete decisions so the work item fails and can be revisited later.
    /// </summary>
    private void EnsureDeleteIsAllowed(ContactIdentityEntity identity, ContactDeduplicationDecision decision)
    {
        if (decision.Action != ContactDeduplicationAction.Delete || identity.Type != ContactIdentityType.LinkedInProfileUrl)
        {
            return;
        }

        logger.LogError(
            "Agent returned delete for protected LinkedIn identity {Identity}. Reason: {Reason}",
            identity.ToDisplayString(),
            decision.Reason);

        throw new InvalidOperationException($"LinkedIn identity '{identity.Id}' cannot be deleted by contact deduplication.");
    }

    /// <summary>
    /// Attaches the unresolved identity to the chosen target contact and schedules the target for follow-up enrichment and rollup.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> AttachAsync(ContactIdentityEntity identity, ContactDeduplicationDecision decision, CancellationToken cancellationToken)
    {
        if (decision.TargetContactId is null)
        {
            throw new InvalidOperationException($"Identity '{identity.Id}' cannot attach without a target contact id.");
        }

        var target = await dbContext.Contacts
            .SingleOrDefaultAsync(contact => contact.Id == decision.TargetContactId, cancellationToken)
            ?? throw new InvalidOperationException($"Identity '{identity.Id}' received an invalid attach target '{decision.TargetContactId}'.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        ApplyCanonicalNames(target, decision);
        identity.ContactId = target.Id;
        identity.Contact = target;
        target.NeedsEnrichment = true;
        if (identity.Participations.Select(participation => participation.Interaction).Any(IsVisibleInteraction))
        {
            target.NeedsRollup = true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Attached identity {Identity} to {Target}. Reason: {Reason}", identity.ToDisplayString(), target.ToDisplayString(), decision.Reason);
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Attached, target.Id);
    }

    /// <summary>
    /// Promotes the unresolved identity into a new canonical contact.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> PromoteAsync(ContactIdentityEntity identity, ContactDeduplicationDecision decision, CancellationToken cancellationToken)
    {
        string displayName = decision.DisplayName
            ?? ConversionHeuristics.NormalizeDedupDisplayName(identity.DisplayName)
            ?? ConversionHeuristics.BestNonEmpty(identity.DisplayName, identity.Value)
            ?? identity.Type.ToString();
        string? givenName = decision.GivenName;
        string? familyName = decision.FamilyName;
        if (givenName is null && familyName is null)
        {
            (givenName, familyName) = ConversionHeuristics.SplitDisplayName(identity.DisplayName);
        }

        var contact = new ContactEntity
        {
            Id = Guid.NewGuid().ToString("D"),
            DisplayName = displayName,
            GivenName = givenName,
            FamilyName = familyName,
            PrimaryCompany = null,
            PrimaryTitle = null,
            StrengthScore = null,
            StrengthLabel = null,
            Summary = null,
            NeedsEnrichment = true,
            NeedsRollup = identity.Participations.Select(participation => participation.Interaction).Any(IsVisibleInteraction),
            SourceMethod = identity.SourceMethod,
            SourceKind = identity.SourceKind,
            SourceConfidence = identity.SourceConfidence,
            SourceEvidence = $"Promoted from unresolved {identity.Type} identity.",
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        await dbContext.Contacts.AddAsync(contact, cancellationToken);
        identity.ContactId = contact.Id;
        identity.Contact = contact;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Promoted identity {Identity} into contact {Contact}. Reason: {Reason}", identity.ToDisplayString(), contact.ToDisplayString(), decision.Reason);
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Promoted, contact.Id);
    }

    /// <summary>
    /// Deletes the unresolved identity after an explicit agent decision.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> DeleteAsync(ContactIdentityEntity identity, ContactDeduplicationDecision decision, CancellationToken cancellationToken)
    {
        await DeleteIdentityAsync(identity, cancellationToken);
        logger.LogInformation("Deleted identity {Identity}. Reason: {Reason}", identity.ToDisplayString(), decision.Reason);
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Deleted, null);
    }

    /// <summary>
    /// Deletes the unresolved identity in one transaction.
    /// </summary>
    private async Task DeleteIdentityAsync(ContactIdentityEntity identity, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        dbContext.ContactIdentities.Remove(identity);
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
    /// Determines whether an interaction is visible enough to count toward surviving contact evidence.
    /// </summary>
    private static bool IsVisibleInteraction(InteractionEntity interaction) =>
        !interaction.NeedsEnrichment && !interaction.IsConfidential && !interaction.IsIrrelevant;

    /// <summary>
    /// Represents the worker outcome for one contact-deduplication review.
    /// </summary>
    public sealed record ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus Status, string? ContactId);

    /// <summary>
    /// Specifies the worker outcome for one contact-deduplication review.
    /// </summary>
    public enum ContactDeduplicationWorkStatus
    {
        /// <summary>
        /// Indicates that the identity was attached to an existing contact.
        /// </summary>
        Attached,

        /// <summary>
        /// Indicates that the identity was promoted into its own canonical contact.
        /// </summary>
        Promoted,

        /// <summary>
        /// Indicates that the identity was deleted.
        /// </summary>
        Deleted,

        /// <summary>
        /// Indicates that the identity could not yet be reviewed.
        /// </summary>
        Skipped,

        /// <summary>
        /// Indicates that the contact-deduplication work item failed.
        /// </summary>
        Error,
    }
}
