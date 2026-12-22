using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Rolls one contact up from interaction-derived evidence inside its own scoped service graph.
/// </summary>
internal sealed class ContactRollupWorker(EvelynDerivedDbContext dbContext, IContactRollupProcessor rollupProcessor, ILogger<ContactRollupWorker> logger)
{
    private const string AttributeSourceEvidence = "Inferred by contact rollup from visible interaction history.";

    /// <summary>
    /// Loads, rolls up, and saves one contact work item.
    /// </summary>
    public async Task<ContactRollupWorkResult> RunAsync(string contactId, CancellationToken cancellationToken = default)
    {
        var contact = await dbContext.Contacts
            .Include(candidate => candidate.Attributes)
            .Include(candidate => candidate.Identities)
            .SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken);
        if (contact is null)
        {
            logger.LogWarning("Contact {ContactId} was not found for rollup.", contactId);
            return new ContactRollupWorkResult(ContactRollupWorkStatus.Error, null);
        }

        // Keep the newest interactions last so partial reviews can take them in chronological order.
        var linkedInteractions = await dbContext.Interactions
            .Include(interaction => interaction.Attributes)
            .Include(interaction => interaction.Notes)
            .Include(interaction => interaction.Participations)
            .ThenInclude(participation => participation.ContactIdentity)
            .Where(interaction => interaction.Participations.Any(participation => participation.ContactIdentity.ContactId == contactId))
            .OrderBy(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc)
            .ThenBy(interaction => interaction.CreatedUtc)
            .ThenBy(interaction => interaction.Id)
            .ToListAsync(cancellationToken);

        // Rolling up over partially-enriched interactions would produce an incomplete history that would
        // need to be recomputed once those interactions finish. Skip now; the timestamp-watermark
        // eligibility check re-queues this contact automatically once enrichment completes.
        if (linkedInteractions.Any(interaction => interaction.NeedsEnrichment))
        {
            logger.LogInformation("Skipped contact rollup for {Contact} because one or more linked interactions still need enrichment.", contact.ToDisplayString());
            return new ContactRollupWorkResult(ContactRollupWorkStatus.Skipped, contact.SourceKind);
        }

        // Capture the run start before the processor call. Setting LastRollupUtc to this moment means
        // that any interaction arriving while the agent is running will have LastUpdatedUtc > runStartedUtc,
        // which re-queues the contact for a follow-up rollup rather than silently dropping the new evidence.
        var runStartedUtc = DateTime.UtcNow;
        var visibleInteractions = linkedInteractions
            .Where(IsVisibleInteraction)
            .ToArray();

        try
        {
            if (visibleInteractions.Length == 0)
            {
                contact.LastRollupUtc = runStartedUtc;
                await dbContext.SaveChangesAsync(cancellationToken);
                logger.LogInformation("Rolled up contact {Contact} with no visible interactions.", contact.ToDisplayString());
                return new ContactRollupWorkResult(ContactRollupWorkStatus.RolledUp, contact.SourceKind);
            }

            var context = new ContactRollupContext(contact, visibleInteractions, runStartedUtc);
            var result = await rollupProcessor.RollupAsync(context, cancellationToken);
            await SaveContactRollupAsync(contact, result, runStartedUtc, cancellationToken);
            logger.LogInformation("Rolled up contact {Contact}.", contact.ToDisplayString());
            return new ContactRollupWorkResult(ContactRollupWorkStatus.RolledUp, contact.SourceKind);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            // Propagate requested shutdown instead of logging it as a rollup failure.
            throw;
        }
        catch (Exception ex)
        {
            logger.LogError(ex, "Failed to roll up contact {Contact}", contact.ToDisplayString());
            return new ContactRollupWorkResult(ContactRollupWorkStatus.Error, contact.SourceKind);
        }
    }

    /// <summary>
    /// Saves the complete relationship assessment and only the attributes owned by rollup.
    /// </summary>
    private async Task SaveContactRollupAsync(ContactEntity contact, ContactRollupResult result, DateTime runStartedUtc, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);
        contact.History = result.History;
        contact.Relationship = result.Relationship;
        contact.RelationshipStrength = result.RelationshipStrength;
        ContactAttributeSynchronizer.Apply(dbContext, contact, result.Attributes, DataSourceKind.ContactRollup, AttributeSourceEvidence);
        contact.LastRollupUtc = runStartedUtc;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Determines whether one interaction is visible enough to count toward rollup evidence.
    /// </summary>
    private static bool IsVisibleInteraction(InteractionEntity interaction) =>
        !interaction.NeedsEnrichment && !interaction.IsConfidential && !interaction.IsIrrelevant;

    /// <summary>
    /// Represents the worker outcome for one contact rollup.
    /// </summary>
    public sealed record ContactRollupWorkResult(ContactRollupWorkStatus Status, DataSourceKind? SourceKind);

    /// <summary>
    /// Specifies the worker outcome for one contact rollup.
    /// </summary>
    public enum ContactRollupWorkStatus
    {
        /// <summary>
        /// Indicates that the contact was rolled up successfully.
        /// </summary>
        RolledUp,

        /// <summary>
        /// Indicates that the contact could not yet be rolled up.
        /// </summary>
        Skipped,

        /// <summary>
        /// Indicates that the contact-rollup work item failed.
        /// </summary>
        Error,
    }
}
