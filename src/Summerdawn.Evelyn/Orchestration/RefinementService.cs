using System.Collections.Concurrent;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Coordinates refinement by running per-item workers in parallel scopes.
/// </summary>
public sealed class RefinementService(EvelynDerivedDbContext dbContext, IContactManager contactManager, IServiceScopeFactory serviceScopeFactory, IOptions<RefinementServiceOptions> options,
    ILogger<RefinementService> logger) : IDisposable
{
    private const string ProcessedStatKey = "Processed";
    private const string SkippedStatKey = "Skipped";
    private const string ErrorsStatKey = "Errors";
    private const string FilteredPrivateStatKey = "FilteredPrivate";
    private const string FilteredIrrelevantStatKey = "FilteredIrrelevant";

    private static IReadOnlyList<InteractionType> EnrichableInteractionTypes { get; } =
    [
        InteractionType.EmailConversation,
        InteractionType.LinkedInConversation,
        InteractionType.CalendarEvent,
    ];

    private readonly SemaphoreSlim interactionMutationGate = new(1, 1);

    private int MaxConcurrentWorkers => Math.Max(1, options.Value.MaxConcurrentWorkers);

    /// <summary>
    /// Runs the interaction-filtering and enrichment pass over all interactions that currently need it.
    /// </summary>
    public async Task<RefinementResult> EnrichInteractionsAsync(CancellationToken cancellationToken = default)
    {
        int startingInteractionCount = await CountRemainingInteractionsAsync(cancellationToken);
        logger.LogInformation(
            "Starting interaction refinement for {InteractionCount} unenriched interactions with up to {WorkerCount} workers.",
            startingInteractionCount,
            MaxConcurrentWorkers);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await ExecuteInteractionRefinementAsync(stats, cancellationToken);
        int remainingInteractionCount = await CountRemainingInteractionsAsync(cancellationToken);

        var result = BuildInteractionRefinementResult(stats);

        logger.LogInformation(
            "Finished interaction refinement with {Processed} processed interactions, {FilteredPrivate} private filters, {FilteredIrrelevant} irrelevant filters, {Errors} errors, and {RemainingInteractions} interactions remaining.",
            result.Processed,
            result.FilteredPrivate,
            result.FilteredIrrelevant,
            result.Errors,
            remainingInteractionCount);

        return result;
    }

    /// <summary>
    /// Runs the interaction-filtering and enrichment pass for one chosen interaction id.
    /// </summary>
    public async Task<RefinementResult> EnrichInteractionAsync(string interactionId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting interaction refinement for interaction {InteractionId}.", interactionId);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var worker = CreateInteractionWorker(scope.ServiceProvider, contactManager);
        var result = await worker.RunAsync(interactionId, interactionMutationGate, cancellationToken);
        UpdateInteractionStats(stats, result.Status, result.InteractionType);

        return BuildInteractionRefinementResult(stats);
    }

    /// <summary>
    /// Runs the contact-enrichment pass over all contacts that currently need it.
    /// </summary>
    public async Task<RefinementResult> EnrichContactsAsync(CancellationToken cancellationToken = default)
    {
        int startingContactCount = await CountRemainingContactsAsync(cancellationToken);
        logger.LogInformation(
            "Starting contact refinement for {ContactCount} unenriched contacts with up to {WorkerCount} workers.",
            startingContactCount,
            MaxConcurrentWorkers);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await ExecuteContactRefinementAsync(stats, cancellationToken);
        int remainingContactCount = await CountRemainingContactsAsync(cancellationToken);

        var result = BuildContactRefinementResult(stats);

        logger.LogInformation(
            "Finished contact refinement with {ContactsProcessed} processed contacts, {ContactsSkipped} skipped contacts, {Errors} errors, and {RemainingContacts} contacts remaining.",
            result.ContactsProcessed,
            result.ContactsSkipped,
            result.Errors,
            remainingContactCount);

        return result;
    }

    /// <summary>
    /// Runs the contact-enrichment pass for one chosen contact id.
    /// </summary>
    public async Task<RefinementResult> EnrichContactAsync(string contactId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting contact refinement for contact {ContactId}.", contactId);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var worker = scope.ServiceProvider.GetRequiredService<ContactEnrichmentWorker>();
        var result = await worker.RunAsync(contactId, cancellationToken);
        UpdateContactEnrichmentStats(stats, result.Status, result.SourceKind);

        return BuildContactRefinementResult(stats);
    }

    /// <summary>
    /// Runs the contact-deduplication pass over all unresolved identities that currently need it.
    /// </summary>
    public async Task<RefinementResult> DeduplicateContactsAsync(CancellationToken cancellationToken = default)
    {
        int startingIdentityCount = await CountRemainingDeduplicationIdentitiesAsync(cancellationToken);
        logger.LogInformation(
            "Starting contact deduplication for {IdentityCount} unresolved identities with up to {WorkerCount} workers.",
            startingIdentityCount,
            MaxConcurrentWorkers);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await ExecuteContactDeduplicationAsync(stats, cancellationToken);
        int remainingIdentityCount = await CountRemainingDeduplicationIdentitiesAsync(cancellationToken);

        var result = BuildContactRefinementResult(stats);

        logger.LogInformation(
            "Finished contact deduplication with {ContactsProcessed} processed identities, {ContactsSkipped} skipped identities, {Errors} errors, and {RemainingIdentities} identities remaining.",
            result.ContactsProcessed,
            result.ContactsSkipped,
            result.Errors,
            remainingIdentityCount);

        return result;
    }

    /// <summary>
    /// Runs contact deduplication for one chosen unresolved identity id.
    /// </summary>
    public async Task<RefinementResult> DeduplicateContactAsync(string identityId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting contact deduplication for identity {IdentityId}.", identityId);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var worker = scope.ServiceProvider.GetRequiredService<ContactDeduplicationWorker>();
        var result = await worker.RunAsync(identityId, cancellationToken);
        UpdateContactDeduplicationStats(stats, result.Status);

        return BuildContactRefinementResult(stats);
    }

    /// <summary>
    /// Runs the LinkedIn-timed attribution prepass and then the contact-rollup pass.
    /// </summary>
    public async Task<RefinementResult> RollupContactsAsync(CancellationToken cancellationToken = default)
    {
        int startingAttributionContactCount = await CountRemainingAttributionContactsAsync(cancellationToken);
        int startingContactCount = await CountRemainingRollupContactsAsync(cancellationToken);
        logger.LogInformation(
            "Starting contact attribution and rollup for {AttributionCount} unrolled LinkedIn contacts and {ContactCount} contacts with newer visible interaction evidence using up to {WorkerCount} workers.",
            startingAttributionContactCount,
            startingContactCount,
            MaxConcurrentWorkers);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        // Attribution and rollup are orchestrated together because attribution only exists to improve rollup input.
        // They still stay as separate workers because attribution mutates the graph, while rollup reads the graph and writes contact-level summary state.
        await ExecuteContactAttributionAsync(stats, cancellationToken);
        // Run rollup only after the attribution prepass so any inferred first-meeting participation is visible in the same batch.
        await ExecuteContactRollupAsync(stats, cancellationToken);
        int remainingAttributionContactCount = await CountRemainingAttributionContactsAsync(cancellationToken);
        int remainingContactCount = await CountRemainingRollupContactsAsync(cancellationToken);

        var result = BuildContactRefinementResult(stats);

        logger.LogInformation(
            "Finished contact attribution and rollup with {ContactsProcessed} processed contacts, {ContactsSkipped} skipped contacts, {Errors} errors, {RemainingAttributionContacts} attribution-eligible contacts remaining, and {RemainingContacts} rollup-eligible contacts remaining.",
            result.ContactsProcessed,
            result.ContactsSkipped,
            result.Errors,
            remainingAttributionContactCount,
            remainingContactCount);

        return result;
    }

    /// <summary>
    /// Runs contact rollup for one chosen contact id regardless of rollup timestamp eligibility.
    /// </summary>
    public async Task<RefinementResult> RollupContactAsync(string contactId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting contact rollup for contact {ContactId}.", contactId);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var worker = scope.ServiceProvider.GetRequiredService<ContactRollupWorker>();
        var result = await worker.RunAsync(contactId, cancellationToken);
        UpdateContactRollupStats(stats, result.Status, result.SourceKind);

        return BuildContactRefinementResult(stats);
    }

    /// <summary>
    /// Runs contact attribution for one chosen contact id regardless of batch eligibility.
    /// </summary>
    public async Task<RefinementResult> AttributeContactAsync(string contactId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting contact attribution for contact {ContactId}.", contactId);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        await using var scope = serviceScopeFactory.CreateAsyncScope();
        var worker = scope.ServiceProvider.GetRequiredService<ContactAttributionWorker>();
        var result = await worker.RunAsync(contactId, cancellationToken);
        UpdateContactAttributionStats(stats, result.Status, result.SourceKind);

        return BuildContactRefinementResult(stats);
    }

    /// <inheritdoc />
    public void Dispose() => interactionMutationGate.Dispose();

    /// <summary>
    /// Runs the interaction-filtering and enrichment pass over all interactions that currently need it.
    /// </summary>
    private async Task<InteractionStageStats> ExecuteInteractionRefinementAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // Build the batch up front so every worker sees one stable snapshot of the queue.
        // Newest interactions go first so refinement works backward from the freshest evidence.
        // CreatedUtc and Id are deterministic tie-breakers for rows that share the same interaction time.
        var interactionIds = await dbContext.Interactions
            .AsNoTracking()
            .Where(interaction =>
                interaction.NeedsEnrichment &&
                EnrichableInteractionTypes.Contains(interaction.Type))
            .OrderByDescending(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc)
            .ThenByDescending(interaction => interaction.CreatedUtc)
            .ThenByDescending(interaction => interaction.Id)
            .Select(interaction => interaction.Id)
            .ToListAsync(cancellationToken);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        // Each worker gets its own DI scope so no EF tracking state is shared across workers.
        // The interactionMutationGate serializes only the write-critical section inside each worker
        // (new identity/participation rows and the final interaction save), so concurrent workers
        // overlap on the slow agent call but queue when mutating the shared graph.
        await Parallel.ForEachAsync(
            interactionIds,
            parallelOptions,
            async (interactionId, token) =>
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var worker = CreateInteractionWorker(scope.ServiceProvider, contactManager);
                var result = await worker.RunAsync(interactionId, interactionMutationGate, token);
                UpdateInteractionStats(stats, result.Status, result.InteractionType);
            });

        var interactionResult = BuildInteractionRefinementResult(stats);
        logger.LogInformation(
            "Finished interaction refinement worker pass with {Processed} processed interactions, {FilteredPrivate} private filters, {FilteredIrrelevant} irrelevant filters, {Errors} errors, and {Remaining} interactions remaining.",
            interactionResult.Processed,
            interactionResult.FilteredPrivate,
            interactionResult.FilteredIrrelevant,
            interactionResult.Errors,
            interactionIds.Count - interactionResult.Processed);

        return new InteractionStageStats(interactionResult.Processed, interactionResult.FilteredPrivate, interactionResult.FilteredIrrelevant, interactionResult.Errors);
    }

    /// <summary>
    /// Runs the contact-enrichment pass after interaction refinement has finished creating candidate contacts.
    /// </summary>
    private async Task<ContactStageStats> ExecuteContactRefinementAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // Alphabetical by DisplayName with Id as a stable tie-breaker so the queue has a consistent,
        // human-readable order and reruns always process contacts in the same sequence.
        // SourceKind is selected alongside Id so the stat label can fall back to it when the worker does not return one.
        var contactIds = await dbContext.Contacts
            .AsNoTracking()
            .Where(contact => contact.NeedsEnrichment)
            .OrderBy(contact => contact.DisplayName)
            .ThenBy(contact => contact.Id)
            .Select(contact => new
            {
                contact.Id,
                contact.SourceKind,
            })
            .ToListAsync(cancellationToken);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        // Contact enrichment workers target different contacts and do not mutate shared identity or
        // participation state, so they are safe to run concurrently without a gate.
        await Parallel.ForEachAsync(
            contactIds,
            parallelOptions,
            async (contactRow, token) =>
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<ContactEnrichmentWorker>();
                var result = await worker.RunAsync(contactRow.Id, token);
                UpdateContactEnrichmentStats(stats, result.Status, result.SourceKind ?? contactRow.SourceKind);
            });

        var contactStats = BuildContactRefinementResult(stats);
        logger.LogInformation(
            "Finished contact refinement worker pass with {Processed} processed contacts, {Skipped} skipped contacts, {Errors} errors, and {Remaining} contacts remaining.",
            contactStats.ContactsProcessed,
            contactStats.ContactsSkipped,
            contactStats.Errors,
            contactIds.Count - contactStats.ContactsProcessed - contactStats.ContactsSkipped);

        return new ContactStageStats(contactStats.ContactsProcessed, contactStats.ContactsSkipped, contactStats.Errors);
    }

    /// <summary>
    /// Runs the contact-deduplication pass over unresolved identities in parallel.
    /// </summary>
    private async Task<ContactStageStats> ExecuteContactDeduplicationAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // Alphabetical by DisplayName with Id as a stable tie-breaker, consistent with how the other
        // contact-processing passes order their queues.
        string[] identityIds = await dbContext.ContactIdentities
            .AsNoTracking()
            .Where(identity => identity.ContactId == null)
            .OrderBy(identity => identity.DisplayName)
            .ThenBy(identity => identity.Id)
            .Select(identity => identity.Id)
            .ToArrayAsync(cancellationToken);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        // Workers deliberately evaluate the graph concurrently. Two identities for the same person can
        // both be promoted if neither sees the other's pending decision, but that rare race is preferable
        // to serializing thousands of independent agent calls.
        await Parallel.ForEachAsync(
            identityIds,
            parallelOptions,
            async (identityId, token) =>
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<ContactDeduplicationWorker>();
                var result = await worker.RunAsync(identityId, token);
                UpdateContactDeduplicationStats(stats, result.Status);
            });

        var dedupStats = BuildContactRefinementResult(stats);
        logger.LogInformation(
            "Finished contact deduplication worker pass with {Processed} processed identities, {Skipped} skipped identities, and {Errors} errors.",
            dedupStats.ContactsProcessed,
            dedupStats.ContactsSkipped,
            dedupStats.Errors);

        return new ContactStageStats(dedupStats.ContactsProcessed, dedupStats.ContactsSkipped, dedupStats.Errors);
    }

    /// <summary>
    /// Runs the contact-attribution pass for eligible LinkedIn contacts before rollup.
    /// </summary>
    private async Task<ContactStageStats> ExecuteContactAttributionAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // Eligibility requires both conditions: the contact has never been rolled up (LastRollupUtc == null)
        // and it has a LinkedIn identity with a known SourceCreatedUtc. Together those conditions mean
        // the LinkedIn connection date is available as the anchor for the 7-day attribution window.
        var contactRows = await dbContext.Contacts
            .AsNoTracking()
            .Where(contact =>
                contact.LastRollupUtc == null &&
                contact.Identities.Any(identity =>
                    identity.ContactId == contact.Id &&
                    identity.Type == ContactIdentityType.LinkedInProfileUrl &&
                    identity.SourceCreatedUtc != null))
            .OrderBy(contact => contact.DisplayName)
            .ThenBy(contact => contact.Id)
            .Select(contact => new
            {
                contact.Id,
                contact.SourceKind,
            })
            .ToListAsync(cancellationToken);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        // Attribution workers target different contacts and only ever add one inferred participation each,
        // so they run concurrently. The worker enforces all deterministic guardrails before calling the agent.
        await Parallel.ForEachAsync(
            contactRows,
            parallelOptions,
            async (contactRow, token) =>
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<ContactAttributionWorker>();
                // The worker owns deterministic eligibility checks plus persistence. The agent only decides whether one supplied event is plausible.
                var result = await worker.RunAsync(contactRow.Id, token);
                UpdateContactAttributionStats(stats, result.Status, result.SourceKind ?? contactRow.SourceKind);
            });

        var attributionStats = BuildContactRefinementResult(stats);
        logger.LogInformation(
            "Finished contact attribution worker pass with {Processed} attributed contacts, {Skipped} skipped contacts, {Errors} errors, and {Remaining} attribution-eligible contacts remaining.",
            attributionStats.ContactsProcessed,
            attributionStats.ContactsSkipped,
            attributionStats.Errors,
            contactRows.Count - attributionStats.ContactsProcessed - attributionStats.ContactsSkipped);

        return new ContactStageStats(attributionStats.ContactsProcessed, attributionStats.ContactsSkipped, attributionStats.Errors);
    }

    /// <summary>
    /// Runs the contact-rollup pass after interaction enrichment and deduplication have established visible contact evidence.
    /// </summary>
    private async Task<ContactStageStats> ExecuteContactRollupAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // A contact re-enters the rollup queue whenever a linked interaction or participation has a
        // LastUpdatedUtc newer than the contact's LastRollupUtc, including participation rows added by
        // the attribution prepass. That means any graph change touching a contact's evidence re-triggers
        // rollup — not just direct interaction updates.
        var contactRows = await dbContext.Contacts
            .AsNoTracking()
            .Where(contact =>
                // Rollup only sees visible interactions. Hidden or not-yet-enriched rows must not shape relationship history.
                dbContext.Participations.Any(participation =>
                    participation.ContactIdentity.ContactId == contact.Id &&
                    !participation.Interaction.NeedsEnrichment &&
                    !participation.Interaction.IsConfidential &&
                    !participation.Interaction.IsIrrelevant &&
                    (contact.LastRollupUtc == null ||
                        participation.Interaction.LastUpdatedUtc > contact.LastRollupUtc ||
                        participation.LastUpdatedUtc > contact.LastRollupUtc)))
            .OrderBy(contact => contact.DisplayName)
            .ThenBy(contact => contact.Id)
            .Select(contact => new
            {
                contact.Id,
                contact.SourceKind,
            })
            .ToListAsync(cancellationToken);

        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        // Rollup workers target different contacts and write only that contact's rollup state, so they
        // run concurrently. Each worker re-checks whether any linked interaction is still pending and
        // skips rather than producing a partial rollup.
        await Parallel.ForEachAsync(
            contactRows,
            parallelOptions,
            async (contactRow, token) =>
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<ContactRollupWorker>();
                var result = await worker.RunAsync(contactRow.Id, token);
                UpdateContactRollupStats(stats, result.Status, result.SourceKind ?? contactRow.SourceKind);
            });

        var rollupStats = BuildContactRefinementResult(stats);
        logger.LogInformation(
            "Finished contact rollup worker pass with {Processed} processed contacts, {Skipped} skipped contacts, {Errors} errors, and {Remaining} contacts remaining.",
            rollupStats.ContactsProcessed,
            rollupStats.ContactsSkipped,
            rollupStats.Errors,
            contactRows.Count - rollupStats.ContactsProcessed - rollupStats.ContactsSkipped);

        return new ContactStageStats(rollupStats.ContactsProcessed, rollupStats.ContactsSkipped, rollupStats.Errors);
    }

    /// <summary>
    /// Counts the interactions that still remain in the refinement queue.
    /// </summary>
    private Task<int> CountRemainingInteractionsAsync(CancellationToken cancellationToken) =>
        dbContext.Interactions.CountAsync(
            interaction =>
                interaction.NeedsEnrichment &&
                EnrichableInteractionTypes.Contains(interaction.Type),
            cancellationToken);

    /// <summary>
    /// Counts the contacts that still remain in the refinement queue.
    /// </summary>
    private Task<int> CountRemainingContactsAsync(CancellationToken cancellationToken) =>
        dbContext.Contacts.CountAsync(contact => contact.NeedsEnrichment, cancellationToken);

    /// <summary>
    /// Counts the contacts that currently have newer visible interaction evidence than their last rollup timestamp.
    /// </summary>
    private Task<int> CountRemainingRollupContactsAsync(CancellationToken cancellationToken) =>
        dbContext.Contacts.CountAsync(
            contact =>
                dbContext.Participations.Any(participation =>
                    participation.ContactIdentity.ContactId == contact.Id &&
                    !participation.Interaction.NeedsEnrichment &&
                    !participation.Interaction.IsConfidential &&
                    !participation.Interaction.IsIrrelevant &&
                    (contact.LastRollupUtc == null ||
                        participation.Interaction.LastUpdatedUtc > contact.LastRollupUtc ||
                        participation.LastUpdatedUtc > contact.LastRollupUtc)),
            cancellationToken);

    /// <summary>
    /// Counts the contacts that are eligible for the LinkedIn-timed attribution prepass.
    /// </summary>
    private Task<int> CountRemainingAttributionContactsAsync(CancellationToken cancellationToken) =>
        dbContext.Contacts.CountAsync(
            contact =>
                contact.LastRollupUtc == null &&
                contact.Identities.Any(identity =>
                    identity.ContactId == contact.Id &&
                    identity.Type == ContactIdentityType.LinkedInProfileUrl &&
                    identity.SourceCreatedUtc != null),
            cancellationToken);

    /// <summary>
    /// Counts the unresolved identities that still remain in the deduplication queue.
    /// </summary>
    private Task<int> CountRemainingDeduplicationIdentitiesAsync(CancellationToken cancellationToken) =>
        dbContext.ContactIdentities.CountAsync(identity => identity.ContactId == null, cancellationToken);

    /// <summary>
    /// Creates one interaction worker in the current scope while reusing the run-scoped contact manager.
    /// </summary>
    private static InteractionEnrichmentWorker CreateInteractionWorker(IServiceProvider services, IContactManager contactManager) =>
        ActivatorUtilities.CreateInstance<InteractionEnrichmentWorker>(services, contactManager);

    #region Stats helpers

    /// <summary>
    /// Increments an integer counter in the per-run statistics map.
    /// </summary>
    private static void IncrementStat(ConcurrentDictionary<string, int> stats, string key) =>
        stats.AddOrUpdate(key, 1, static (_, current) => current + 1);

    private static void UpdateInteractionStats(ConcurrentDictionary<string, int> stats, InteractionEnrichmentWorker.InteractionWorkStatus status, InteractionType? interactionType)
    {
        switch (status)
        {
            case InteractionEnrichmentWorker.InteractionWorkStatus.Enriched:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, interactionType?.ToString() ?? "Unknown");
                break;
            case InteractionEnrichmentWorker.InteractionWorkStatus.FilteredPrivate:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, FilteredPrivateStatKey);
                IncrementStat(stats, $"Filtered:{interactionType?.ToString() ?? "Unknown"}");
                break;
            case InteractionEnrichmentWorker.InteractionWorkStatus.FilteredIrrelevant:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, FilteredIrrelevantStatKey);
                IncrementStat(stats, $"Filtered:{interactionType?.ToString() ?? "Unknown"}");
                break;
            case InteractionEnrichmentWorker.InteractionWorkStatus.Error:
                IncrementStat(stats, ErrorsStatKey);
                break;
        }
    }

    private static void UpdateContactEnrichmentStats(ConcurrentDictionary<string, int> stats, ContactEnrichmentWorker.ContactWorkStatus status, DataSourceKind? sourceKind)
    {
        switch (status)
        {
            case ContactEnrichmentWorker.ContactWorkStatus.Enriched:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, "Contact");
                IncrementStat(stats, $"Contact:{sourceKind}");
                break;
            case ContactEnrichmentWorker.ContactWorkStatus.Skipped:
                IncrementStat(stats, SkippedStatKey);
                IncrementStat(stats, "Contact:Skipped");
                break;
            case ContactEnrichmentWorker.ContactWorkStatus.Error:
                IncrementStat(stats, ErrorsStatKey);
                break;
        }
    }

    private static void UpdateContactDeduplicationStats(ConcurrentDictionary<string, int> stats, ContactDeduplicationWorker.ContactDeduplicationWorkStatus status)
    {
        switch (status)
        {
            case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Attached:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, "Dedup:Attached");
                break;
            case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, "Dedup:Promoted");
                break;
            case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Deleted:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, "Dedup:Deleted");
                break;
            case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Skipped:
                IncrementStat(stats, SkippedStatKey);
                IncrementStat(stats, "Dedup:Skipped");
                break;
            case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Error:
                IncrementStat(stats, ErrorsStatKey);
                break;
        }
    }

    private static void UpdateContactAttributionStats(ConcurrentDictionary<string, int> stats, ContactAttributionWorker.ContactAttributionWorkStatus status, DataSourceKind? sourceKind)
    {
        switch (status)
        {
            case ContactAttributionWorker.ContactAttributionWorkStatus.Attributed:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, "Attribution");
                IncrementStat(stats, $"Attribution:{sourceKind}");
                break;
            case ContactAttributionWorker.ContactAttributionWorkStatus.Skipped:
                IncrementStat(stats, SkippedStatKey);
                IncrementStat(stats, "Attribution:Skipped");
                break;
            case ContactAttributionWorker.ContactAttributionWorkStatus.Error:
                IncrementStat(stats, ErrorsStatKey);
                break;
        }
    }

    private static void UpdateContactRollupStats(ConcurrentDictionary<string, int> stats, ContactRollupWorker.ContactRollupWorkStatus status, DataSourceKind? sourceKind)
    {
        switch (status)
        {
            case ContactRollupWorker.ContactRollupWorkStatus.RolledUp:
                IncrementStat(stats, ProcessedStatKey);
                IncrementStat(stats, "Rollup");
                IncrementStat(stats, $"Rollup:{sourceKind}");
                break;
            case ContactRollupWorker.ContactRollupWorkStatus.Skipped:
                IncrementStat(stats, SkippedStatKey);
                IncrementStat(stats, "Rollup:Skipped");
                break;
            case ContactRollupWorker.ContactRollupWorkStatus.Error:
                IncrementStat(stats, ErrorsStatKey);
                break;
        }
    }

    private static RefinementResult BuildInteractionRefinementResult(ConcurrentDictionary<string, int> stats)
    {
        var copiedStats = new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase);
        int processed = RemoveStat(copiedStats, ProcessedStatKey);
        int filteredPrivate = RemoveStat(copiedStats, FilteredPrivateStatKey);
        int filteredIrrelevant = RemoveStat(copiedStats, FilteredIrrelevantStatKey);
        int errors = RemoveStat(copiedStats, ErrorsStatKey);
        RemoveStat(copiedStats, SkippedStatKey);
        return new RefinementResult(processed, filteredPrivate, filteredIrrelevant, 0, 0, errors, copiedStats);
    }

    private static RefinementResult BuildContactRefinementResult(ConcurrentDictionary<string, int> stats)
    {
        var copiedStats = new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase);
        int processed = RemoveStat(copiedStats, ProcessedStatKey);
        int skipped = RemoveStat(copiedStats, SkippedStatKey);
        int errors = RemoveStat(copiedStats, ErrorsStatKey);
        RemoveStat(copiedStats, FilteredPrivateStatKey);
        RemoveStat(copiedStats, FilteredIrrelevantStatKey);
        return new RefinementResult(0, 0, 0, processed, skipped, errors, copiedStats);
    }

    private static int RemoveStat(IDictionary<string, int> stats, string key)
    {
        if (!stats.TryGetValue(key, out int value))
        {
            return 0;
        }

        stats.Remove(key);
        return value;
    }

    private sealed record InteractionStageStats(int Processed, int FilteredPrivate, int FilteredIrrelevant, int Errors);

    private sealed record ContactStageStats(int Processed, int Skipped, int Errors);

    #endregion
}
