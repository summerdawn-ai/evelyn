using System.Collections.Concurrent;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Conversion;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Refinement;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Coordinates stage-three refinement by running per-item workers in parallel scopes.
/// </summary>
public sealed class RefinementService(EvelynDerivedDbContext dbContext, IContactManager contactManager, IServiceScopeFactory serviceScopeFactory, IOptions<RefinementServiceOptions> options,
    ILogger<RefinementService> logger) : IDisposable
{
    private readonly SemaphoreSlim interactionMutationGate = new(1, 1);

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

        await contactManager.InitializeAsync(cancellationToken);
        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var interactionStats = await ExecuteInteractionRefinementAsync(stats, cancellationToken);
        int remainingInteractionCount = await CountRemainingInteractionsAsync(cancellationToken);

        var result = new RefinementResult(interactionStats.Processed, interactionStats.FilteredPrivate, interactionStats.FilteredIrrelevant, 0, 0, interactionStats.Errors,
            new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase));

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
        var contactStats = await ExecuteContactRefinementAsync(stats, cancellationToken);
        int remainingContactCount = await CountRemainingContactsAsync(cancellationToken);

        var result = new RefinementResult(0, 0, 0, contactStats.Processed, contactStats.Skipped, contactStats.Errors,
            new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase));

        logger.LogInformation(
            "Finished contact refinement with {ContactsProcessed} processed contacts, {ContactsSkipped} skipped contacts, {Errors} errors, and {RemainingContacts} contacts remaining.",
            result.ContactsProcessed,
            result.ContactsSkipped,
            result.Errors,
            remainingContactCount);

        return result;
    }

    /// <summary>
    /// Runs the contact-deduplication pass over all contacts that currently need it.
    /// </summary>
    public async Task<RefinementResult> DeduplicateContactsAsync(CancellationToken cancellationToken = default)
    {
        int startingContactCount = await CountRemainingDeduplicationContactsAsync(cancellationToken);
        logger.LogInformation("Starting contact deduplication for {ContactCount} contacts.", startingContactCount);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var dedupStats = await ExecuteContactDeduplicationAsync(stats, cancellationToken);
        int remainingContactCount = await CountRemainingDeduplicationContactsAsync(cancellationToken);

        var result = new RefinementResult(0, 0, 0, dedupStats.Processed, dedupStats.Skipped, dedupStats.Errors, new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase));

        logger.LogInformation(
            "Finished contact deduplication with {ContactsProcessed} processed contacts, {ContactsSkipped} skipped contacts, {Errors} errors, and {RemainingContacts} contacts remaining.",
            result.ContactsProcessed,
            result.ContactsSkipped,
            result.Errors,
            remainingContactCount);

        return result;
    }

    /// <summary>
    /// Runs contact deduplication for one chosen contact id and follows merge targets until that lineage settles.
    /// </summary>
    public async Task<RefinementResult> DeduplicateContactAsync(string contactId, CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Starting contact deduplication for contact {ContactId}.", contactId);

        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        int processed = 0;
        int skipped = 0;
        int errors = 0;
        string? currentContactId = contactId;

        while (!string.IsNullOrWhiteSpace(currentContactId))
        {
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var worker = scope.ServiceProvider.GetRequiredService<ContactDeduplicationWorker>();
            var result = await worker.RunAsync(currentContactId, cancellationToken);
            switch (result.Status)
            {
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted:
                    processed++;
                    IncrementStat(stats, "Dedup:Promoted");
                    currentContactId = null;
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Merged:
                    processed++;
                    IncrementStat(stats, "Dedup:Merged");
                    currentContactId = result.NextContactId;
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Deleted:
                    processed++;
                    IncrementStat(stats, "Dedup:Deleted");
                    currentContactId = null;
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Skipped:
                    skipped++;
                    IncrementStat(stats, "Dedup:Skipped");
                    currentContactId = null;
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Error:
                    errors++;
                    currentContactId = null;
                    break;
            }
        }

        return new RefinementResult(0, 0, 0, processed, skipped, errors, new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase));
    }

    /// <inheritdoc />
    public void Dispose() => interactionMutationGate.Dispose();

    /// <summary>
    /// Runs the interaction-filtering and enrichment pass over all interactions that currently need it.
    /// </summary>
    private async Task<InteractionStageStats> ExecuteInteractionRefinementAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        var interactionIds = await dbContext.Interactions
            .AsNoTracking()
            .Where(interaction =>
                interaction.NeedsEnrichment &&
                SourceReferenceParser.EnrichableInteractionTypes.Contains(interaction.Type))
            .OrderBy(interaction => interaction.StartedAtUtc ?? interaction.EndedAtUtc)
            .ThenBy(interaction => interaction.CreatedUtc)
            .ThenBy(interaction => interaction.Id)
            .Select(interaction => interaction.Id)
            .ToListAsync(cancellationToken);

        int processed = 0;
        int filteredPrivate = 0;
        int filteredIrrelevant = 0;
        int errors = 0;
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(
            interactionIds,
            parallelOptions,
            async (interactionId, token) =>
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var worker = CreateInteractionWorker(scope.ServiceProvider, contactManager);
                var result = await worker.RunAsync(interactionId, interactionMutationGate, token);
                switch (result.Status)
                {
                    case InteractionEnrichmentWorker.InteractionWorkStatus.Enriched:
                        Interlocked.Increment(ref processed);
                        IncrementStat(stats, result.InteractionType?.ToString() ?? "Unknown");
                        break;
                    case InteractionEnrichmentWorker.InteractionWorkStatus.FilteredPrivate:
                        Interlocked.Increment(ref processed);
                        Interlocked.Increment(ref filteredPrivate);
                        IncrementStat(stats, $"Filtered:{result.InteractionType?.ToString() ?? "Unknown"}");
                        break;
                    case InteractionEnrichmentWorker.InteractionWorkStatus.FilteredIrrelevant:
                        Interlocked.Increment(ref processed);
                        Interlocked.Increment(ref filteredIrrelevant);
                        IncrementStat(stats, $"Filtered:{result.InteractionType?.ToString() ?? "Unknown"}");
                        break;
                    case InteractionEnrichmentWorker.InteractionWorkStatus.FilteredPrivateAndIrrelevant:
                        Interlocked.Increment(ref processed);
                        Interlocked.Increment(ref filteredPrivate);
                        Interlocked.Increment(ref filteredIrrelevant);
                        IncrementStat(stats, $"Filtered:{result.InteractionType?.ToString() ?? "Unknown"}");
                        break;
                    case InteractionEnrichmentWorker.InteractionWorkStatus.Error:
                        Interlocked.Increment(ref errors);
                        break;
                }
            });

        logger.LogInformation(
            "Finished interaction refinement worker pass with {Processed} processed interactions, {FilteredPrivate} private filters, {FilteredIrrelevant} irrelevant filters, {Errors} errors, and {Remaining} interactions remaining.",
            processed,
            filteredPrivate,
            filteredIrrelevant,
            errors,
            interactionIds.Count - processed);

        return new InteractionStageStats(processed, filteredPrivate, filteredIrrelevant, errors);
    }

    /// <summary>
    /// Runs the contact-enrichment pass after interaction refinement has finished creating candidate contacts.
    /// </summary>
    private async Task<ContactStageStats> ExecuteContactRefinementAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        var contactIds = await dbContext.Contacts
            .AsNoTracking()
            .Where(contact => contact.NeedsEnrichment)
            .OrderBy(contact => contact.Id)
            .Select(contact => new
            {
                contact.Id,
                contact.SourceKind,
            })
            .ToListAsync(cancellationToken);

        int processed = 0;
        int skipped = 0;
        int errors = 0;
        var parallelOptions = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        await Parallel.ForEachAsync(
            contactIds,
            parallelOptions,
            async (contactRow, token) =>
            {
                await using var scope = serviceScopeFactory.CreateAsyncScope();
                var worker = scope.ServiceProvider.GetRequiredService<ContactEnrichmentWorker>();
                var result = await worker.RunAsync(contactRow.Id, token);
                switch (result.Status)
                {
                    case ContactEnrichmentWorker.ContactWorkStatus.Enriched:
                        Interlocked.Increment(ref processed);
                        IncrementStat(stats, "Contact");
                        IncrementStat(stats, $"Contact:{result.SourceKind ?? contactRow.SourceKind}");
                        break;
                    case ContactEnrichmentWorker.ContactWorkStatus.Skipped:
                        Interlocked.Increment(ref skipped);
                        IncrementStat(stats, "Contact:Skipped");
                        break;
                    case ContactEnrichmentWorker.ContactWorkStatus.Error:
                        Interlocked.Increment(ref errors);
                        break;
                }
            });

        logger.LogInformation(
            "Finished contact refinement worker pass with {Processed} processed contacts, {Skipped} skipped contacts, {Errors} errors, and {Remaining} contacts remaining.",
            processed,
            skipped,
            errors,
            contactIds.Count - processed - skipped);

        return new ContactStageStats(processed, skipped, errors);
    }

    /// <summary>
    /// Runs the contact-deduplication pass one contact at a time because contact merges mutate shared graph ownership.
    /// </summary>
    private async Task<ContactStageStats> ExecuteContactDeduplicationAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        string[] contactIds = await dbContext.Contacts
            .AsNoTracking()
            .Where(contact => contact.NeedsDeduplication)
            .OrderBy(contact => contact.Id)
            .Select(contact => contact.Id)
            .ToArrayAsync(cancellationToken);
        int processed = 0;
        int skipped = 0;
        int errors = 0;
        var queuedContactIds = new Queue<string>(contactIds);
        var seenContactIds = new HashSet<string>(contactIds, StringComparer.Ordinal);

        while (queuedContactIds.Count > 0)
        {
            string contactId = queuedContactIds.Dequeue();
            await using var scope = serviceScopeFactory.CreateAsyncScope();
            var worker = scope.ServiceProvider.GetRequiredService<ContactDeduplicationWorker>();
            var result = await worker.RunAsync(contactId, cancellationToken);
            switch (result.Status)
            {
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Promoted:
                    processed++;
                    IncrementStat(stats, "Dedup:Promoted");
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Merged:
                    processed++;
                    IncrementStat(stats, "Dedup:Merged");
                    if (!string.IsNullOrWhiteSpace(result.NextContactId) && seenContactIds.Add(result.NextContactId))
                    {
                        queuedContactIds.Enqueue(result.NextContactId);
                    }
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Deleted:
                    processed++;
                    IncrementStat(stats, "Dedup:Deleted");
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Skipped:
                    skipped++;
                    IncrementStat(stats, "Dedup:Skipped");
                    break;
                case ContactDeduplicationWorker.ContactDeduplicationWorkStatus.Error:
                    errors++;
                    break;
            }
        }

        logger.LogInformation(
            "Finished contact deduplication worker pass with {Processed} processed contacts, {Skipped} skipped contacts, and {Errors} errors.",
            processed,
            skipped,
            errors);

        return new ContactStageStats(processed, skipped, errors);
    }

    /// <summary>
    /// Counts the interactions that still remain in the stage-three queue.
    /// </summary>
    private Task<int> CountRemainingInteractionsAsync(CancellationToken cancellationToken) =>
        dbContext.Interactions.CountAsync(
            interaction =>
                interaction.NeedsEnrichment &&
                SourceReferenceParser.EnrichableInteractionTypes.Contains(interaction.Type),
            cancellationToken);

    /// <summary>
    /// Counts the contacts that still remain in the stage-three queue.
    /// </summary>
    private Task<int> CountRemainingContactsAsync(CancellationToken cancellationToken) =>
        dbContext.Contacts.CountAsync(contact => contact.NeedsEnrichment, cancellationToken);

    /// <summary>
    /// Counts the contacts that still remain in the deduplication queue.
    /// </summary>
    private Task<int> CountRemainingDeduplicationContactsAsync(CancellationToken cancellationToken) =>
        dbContext.Contacts.CountAsync(contact => contact.NeedsDeduplication, cancellationToken);

    /// <summary>
    /// Increments an integer counter in the per-run statistics map.
    /// </summary>
    private static void IncrementStat(ConcurrentDictionary<string, int> stats, string key) =>
        stats.AddOrUpdate(key, 1, static (_, current) => current + 1);

    /// <summary>
    /// Creates one interaction worker in the current scope while reusing the run-scoped contact manager.
    /// </summary>
    private static InteractionEnrichmentWorker CreateInteractionWorker(IServiceProvider services, IContactManager contactManager) =>
        ActivatorUtilities.CreateInstance<InteractionEnrichmentWorker>(services, contactManager);

    private int MaxConcurrentWorkers => Math.Max(1, options.Value.MaxConcurrentWorkers);

    private sealed record InteractionStageStats(int Processed, int FilteredPrivate, int FilteredIrrelevant, int Errors);

    private sealed record ContactStageStats(int Processed, int Skipped, int Errors);
}
