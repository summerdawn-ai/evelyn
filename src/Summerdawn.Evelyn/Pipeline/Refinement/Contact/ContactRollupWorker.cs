using Microsoft.EntityFrameworkCore;

using Summerdawn.Evelyn.Database.Derived;

using static Summerdawn.Evelyn.StringHelper;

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
            .Include(candidate => candidate.Notes)
            .Include(candidate => candidate.Identities)
            .SingleOrDefaultAsync(candidate => candidate.Id == contactId, cancellationToken);
        if (contact is null)
        {
            logger.LogWarning("Contact {ContactId} was not found for rollup.", contactId);
            return new ContactRollupWorkResult(ContactRollupWorkStatus.Error, null);
        }

        // Chronological order matters here: the rollup processor writes a relationship history narrative
        // and the sequence of interactions is part of that story. Oldest-first means the agent sees the
        // relationship arc from first contact to most recent without needing to sort in the prompt.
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

            var context = new ContactRollupContext(contact, visibleInteractions, BuildAggregatedInteractionAttributes(visibleInteractions));
            var patch = await rollupProcessor.RollupAsync(context, cancellationToken);
            await SaveContactRollupAsync(contact, patch, runStartedUtc, cancellationToken);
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
    /// Builds grouped interaction-attribute aggregates for rollup prompt evidence.
    /// </summary>
    internal static IReadOnlyList<InteractionAttributeAggregate> BuildAggregatedInteractionAttributes(IEnumerable<InteractionEntity> interactions) =>
        interactions
            .SelectMany(interaction => interaction.Attributes)
            .Where(attribute => !string.IsNullOrWhiteSpace(attribute.Value))
            .GroupBy(attribute => BuildAttributeKey(attribute.Type, attribute.Relation, attribute.Value))
            .Select(group =>
            {
                var first = group.First();
                return new InteractionAttributeAggregate(first.Type, first.Value, first.Relation, group.Count());
            })
            .OrderByDescending(attribute => attribute.Occurrences)
            .ThenBy(attribute => attribute.Type)
            .ThenBy(attribute => attribute.Relation, StringComparer.OrdinalIgnoreCase)
            .ThenBy(attribute => attribute.Value, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    /// <summary>
    /// Saves one contact's rollup patch as a transaction and updates only rollup-owned rows.
    /// </summary>
    private async Task SaveContactRollupAsync(ContactEntity contact, ContactRollupPatch patch, DateTime runStartedUtc, CancellationToken cancellationToken)
    {
        await using var transaction = await dbContext.Database.BeginTransactionAsync(cancellationToken);

        if (patch.History is not null)
        {
            contact.History = NormalizeNull(patch.History);
        }

        if (patch.Relationship is not null)
        {
            contact.Relationship = patch.Relationship.Value;
        }

        if (patch.RelationshipStrength is not null)
        {
            contact.RelationshipStrength = patch.RelationshipStrength.Value;
        }

        AddRollupAttributes(contact, patch.AttributesToAdd);
        AddRollupNotes(contact, patch.NotesToAdd);
        contact.LastRollupUtc = runStartedUtc;

        await dbContext.SaveChangesAsync(cancellationToken);
        await transaction.CommitAsync(cancellationToken);
    }

    /// <summary>
    /// Adds new rollup-owned contact attributes after semantic deduplication.
    /// </summary>
    private void AddRollupAttributes(ContactEntity contact, IReadOnlyList<ContactEnrichmentAttribute> attributesToAdd)
    {
        var existingKeys = contact.Attributes
            .Where(attribute => attribute.SourceKind == DataSourceKind.ContactRollup)
            .Select(BuildAttributeKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var attribute in attributesToAdd)
        {
            string key = BuildAttributeKey(attribute);
            if (!existingKeys.Add(key))
            {
                continue;
            }

            dbContext.ContactAttributes.Add(
                new ContactAttributeEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    ContactId = contact.Id,
                    Type = attribute.Type,
                    Value = attribute.Value,
                    Relation = attribute.Relation,
                    Stability = attribute.Stability,
                    SourceMethod = DataSourceMethod.Llm,
                    SourceKind = DataSourceKind.ContactRollup,
                    SourceConfidence = 0.9,
                    SourceEvidence = AttributeSourceEvidence,
                });
        }
    }

    /// <summary>
    /// Adds new rollup-owned contact notes after semantic deduplication.
    /// </summary>
    private void AddRollupNotes(ContactEntity contact, IReadOnlyList<ContactEnrichmentNote> notesToAdd)
    {
        var existingKeys = contact.Notes
            .Where(note => note.SourceKind == DataSourceKind.ContactRollup)
            .Select(BuildNoteKey)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        foreach (var note in notesToAdd)
        {
            string key = BuildNoteKey(note);
            if (!existingKeys.Add(key))
            {
                continue;
            }

            dbContext.ContactNotes.Add(
                new ContactNoteEntity
                {
                    Id = Guid.NewGuid().ToString("D"),
                    ContactId = contact.Id,
                    Type = note.Type,
                    Text = note.Text,
                    SourceMethod = DataSourceMethod.Llm,
                    SourceKind = DataSourceKind.ContactRollup,
                    SourceConfidence = 0.9,
                    SourceEvidence = null,
                });
        }
    }

    /// <summary>
    /// Determines whether one interaction is visible enough to count toward rollup evidence.
    /// </summary>
    private static bool IsVisibleInteraction(InteractionEntity interaction) =>
        !interaction.NeedsEnrichment && !interaction.IsConfidential && !interaction.IsIrrelevant;

    /// <summary>
    /// Builds a normalized comparison key for one contact attribute.
    /// </summary>
    private static string BuildAttributeKey(ContactAttributeEntity attribute) => BuildAttributeKey(attribute.Type, attribute.Relation, attribute.Value);

    /// <summary>
    /// Builds a normalized comparison key for one desired rollup attribute.
    /// </summary>
    private static string BuildAttributeKey(ContactEnrichmentAttribute attribute) => BuildAttributeKey(attribute.Type, attribute.Relation, attribute.Value);

    /// <summary>
    /// Builds a normalized comparison key for one attribute payload.
    /// </summary>
    private static string BuildAttributeKey(AttributeType type, string? relation, string value) =>
        $"{type}|{NormalizeComparisonValue(relation)}|{NormalizeComparisonValue(value)}";

    /// <summary>
    /// Builds a normalized comparison key for one contact note.
    /// </summary>
    private static string BuildNoteKey(ContactNoteEntity note) => BuildNoteKey(note.Type, note.Text);

    /// <summary>
    /// Builds a normalized comparison key for one desired rollup note.
    /// </summary>
    private static string BuildNoteKey(ContactEnrichmentNote note) => BuildNoteKey(note.Type, note.Text);

    /// <summary>
    /// Builds a normalized comparison key for one note payload.
    /// </summary>
    private static string BuildNoteKey(NoteType type, string text) =>
        $"{type}|{NormalizeComparisonValue(text)}";

    /// <summary>
    /// Normalizes nullable text for stable comparisons.
    /// </summary>
    private static string NormalizeComparisonValue(string? value) =>
        (NormalizeWhitespace(value) ?? string.Empty).ToLowerInvariant();

    /// <summary>
    /// Trims a text value and converts blank strings into <see langword="null"/>.
    /// </summary>
    private static string? NormalizeNull(string? value) => string.IsNullOrWhiteSpace(value) ? null : value.Trim();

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
