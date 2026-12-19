using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Deduplicates one unresolved identity by skipping unstable interaction evidence and then applying an agent-backed attach/promote/delete decision.
/// </summary>
internal sealed class ContactDeduplicationWorker(EvelynDerivedDbContext dbContext, IContactDeduplicationProcessor deduplicationProcessor, ILogger<ContactDeduplicationWorker> logger)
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
            if (context.CandidateInteractions.Count == 0 && IsEligibleForDeletion(identity))
            {
                return await DeleteAsync(identity, "It has no meaningful interactions", cancellationToken);
            }

            var decision = CoerceProtectedDeleteToPromote(identity, await deduplicationProcessor.DeduplicateAsync(context, cancellationToken));
            return decision.Action switch
            {
                ContactDeduplicationAction.Attach => await AttachAsync(identity, decision.TargetContactId, decision.Reason, cancellationToken),
                ContactDeduplicationAction.Promote => await PromoteAsync(identity, decision.Reason, cancellationToken),
                ContactDeduplicationAction.Skip => Skip(identity, decision.Reason),
                ContactDeduplicationAction.Delete => await DeleteAsync(identity, decision.Reason, cancellationToken),
                _ => throw new InvalidOperationException($"Unsupported deduplication action '{decision.Action}'."),
            };
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Propagate requested shutdown instead of logging it as a deduplication failure.
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to deduplicate identity {Identity}", identity.ToDisplayString());
            return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Error, null);
        }
    }

    /// <summary>
    /// Builds the agent context from the unresolved identity and its visible enriched interaction evidence.
    /// </summary>
    internal static ContactDeduplicationContext BuildContext(ContactIdentityEntity candidateIdentity)
    {
        var candidateInteractions = candidateIdentity.Participations
            .Select(participation => participation.Interaction)
            .Where(IsVisibleInteraction)
            .DistinctBy(interaction => interaction.Id)
            .OrderByDescending(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc)
            .ToArray();
        return new ContactDeduplicationContext(candidateIdentity, candidateInteractions);
    }

    /// <summary>
    /// Coerces protected delete decisions into promote decisions.
    /// </summary>
    private ContactDeduplicationDecision CoerceProtectedDeleteToPromote(ContactIdentityEntity identity, ContactDeduplicationDecision decision)
    {
        if (decision.Action != ContactDeduplicationAction.Delete || IsEligibleForDeletion(identity))
        {
            return decision;
        }

        logger.LogWarning("Agent returned delete for protected LinkedIn identity {Identity}; promoting instead. Reason: {Reason}", identity.ToDisplayString(), NormalizeLogReason(decision.Reason));
        return decision with { Action = ContactDeduplicationAction.Promote };
    }

    /// <summary>
    /// Determines whether an unresolved identity can be deleted without preserving it as a durable source-backed contact.
    /// </summary>
    internal static bool IsEligibleForDeletion(ContactIdentityEntity identity) => identity.Type != ContactIdentityType.LinkedInProfileUrl;

    /// <summary>
    /// Attaches the unresolved identity to the chosen target contact and queues enrichment for profile identities.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> AttachAsync(ContactIdentityEntity identity, string? targetContactId, string? reason, CancellationToken cancellationToken)
    {
        if (targetContactId is null)
        {
            throw new InvalidOperationException($"Identity '{identity.Id}' cannot attach without a target contact id.");
        }

        var target = await dbContext.Contacts
            .SingleOrDefaultAsync(contact => contact.Id == targetContactId, cancellationToken)
            ?? throw new InvalidOperationException($"Identity '{identity.Id}' received an invalid attach target '{targetContactId}'.");

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        identity.ContactId = target.Id;
        identity.Contact = target;
        string? attachmentEvidence = BuildDecisionEvidence("Attached", reason);
        identity.SourceEvidence = AppendSourceEvidence(identity.SourceEvidence, attachmentEvidence);
        if (IdentityHelper.IsContactProfileIdentity(identity))
        {
            target.NeedsEnrichment = true;
        }

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Attached identity {Identity} to {Target}. Reason: {Reason}", identity.ToDisplayString(), target.ToDisplayString(), NormalizeLogReason(reason));
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Attached, target.Id);
    }

    /// <summary>
    /// Promotes the unresolved identity into a new canonical contact.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> PromoteAsync(ContactIdentityEntity identity, string? reason, CancellationToken cancellationToken)
    {
        var contact = new ContactEntity
        {
            Id = Guid.NewGuid().ToString("D"),
            DisplayName = identity.DisplayName,
            GivenName = null,
            FamilyName = null,
            NeedsEnrichment = true,
            SourceMethod = DataSourceMethod.Llm,
            SourceKind = identity.SourceKind,
            SourceConfidence = 0.9,
            SourceEvidence = BuildDecisionEvidence($"Promoted from unresolved {identity.Type} identity", reason),
        };

        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        await dbContext.Contacts.AddAsync(contact, cancellationToken);
        identity.ContactId = contact.Id;
        identity.Contact = contact;
        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);

        logger.LogInformation("Promoted identity {Identity} into contact {Contact}. Reason: {Reason}", identity.ToDisplayString(), contact.ToDisplayString(), NormalizeLogReason(reason));
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Promoted, contact.Id);
    }

    /// <summary>
    /// Leaves an identity unresolved until more evidence or a matching contact becomes available.
    /// </summary>
    private ContactDeduplicationWorkResult Skip(ContactIdentityEntity identity, string? reason)
    {
        logger.LogInformation("Left identity {Identity} unresolved for a later deduplication pass. Reason: {Reason}", identity.ToDisplayString(), NormalizeLogReason(reason));
        return new ContactDeduplicationWorkResult(ContactDeduplicationWorkStatus.Skipped, null);
    }

    /// <summary>
    /// Deletes the unresolved identity after an explicit agent decision.
    /// </summary>
    private async Task<ContactDeduplicationWorkResult> DeleteAsync(ContactIdentityEntity identity, string? reason, CancellationToken cancellationToken)
    {
        await DeleteIdentityAsync(identity, cancellationToken);
        logger.LogInformation("Deleted identity {Identity}. Reason: {Reason}", identity.ToDisplayString(), NormalizeLogReason(reason));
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
    /// Determines whether an interaction is visible enough to count toward surviving contact evidence.
    /// </summary>
    private static bool IsVisibleInteraction(InteractionEntity interaction) =>
        !interaction.NeedsEnrichment && !interaction.IsConfidential && !interaction.IsIrrelevant;

    /// <summary>
    /// Builds a single evidence string from the agent decision and optional rationale.
    /// </summary>
    private static string BuildDecisionEvidence(string action, string? reason) =>
        string.IsNullOrWhiteSpace(reason) ? action : $"{action} because {reason.Trim()}";

    /// <summary>
    /// Appends one evidence fragment to existing source evidence.
    /// </summary>
    private static string AppendSourceEvidence(string? existingSourceEvidence, string addition)
    {
        string trimmedAddition = addition.Trim();
        return string.IsNullOrWhiteSpace(existingSourceEvidence)
            ? trimmedAddition
            : $"{existingSourceEvidence.TrimEnd()} {trimmedAddition}";
    }

    /// <summary>
    /// Normalizes the agent reason for structured logs.
    /// </summary>
    private static string NormalizeLogReason(string? reason) => string.IsNullOrWhiteSpace(reason) ? "(none)" : reason.Trim();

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
