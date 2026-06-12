using System.Collections.Concurrent;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Derived;
using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Coordinates stage-three enrichment by running per-item workers in parallel scopes.
/// </summary>
public sealed class EnrichService(EvelynDerivedDbContext dbContext, IContactManager contactManager, IServiceScopeFactory serviceScopeFactory, IOptions<EnrichServiceOptions> options, ILogger<EnrichService> logger) : IDisposable
{
    private readonly SemaphoreSlim interactionMutationGate = new(1, 1);

    /// <summary>
    /// Runs the stage-three enrichment pipeline over derived interactions first and contacts afterwards.
    /// </summary>
    public async Task<EnrichRunResult> RunAsync(CancellationToken cancellationToken = default)
    {
        int startingInteractionCount = await CountRemainingInteractionsAsync(cancellationToken);
        int startingContactCount = await CountRemainingContactsAsync(cancellationToken);
        logger.LogInformation(
            "Starting parallel stage-three enrichment for {InteractionCount} unenriched interactions and {ContactCount} unenriched contacts with up to {WorkerCount} workers.",
            startingInteractionCount,
            startingContactCount,
            MaxConcurrentWorkers);

        await contactManager.InitializeAsync(cancellationToken);
        var stats = new ConcurrentDictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var interactionStats = await EnrichInteractionsAsync(stats, cancellationToken);
        var contactStats = await EnrichContactsAsync(stats, cancellationToken);
        int remainingInteractionCount = await CountRemainingInteractionsAsync(cancellationToken);
        int remainingContactCount = await CountRemainingContactsAsync(cancellationToken);

        var result = new EnrichRunResult(interactionStats.Processed, interactionStats.FilteredPrivate, interactionStats.FilteredIrrelevant, contactStats.Processed, contactStats.Skipped,
            interactionStats.Errors + contactStats.Errors, new Dictionary<string, int>(stats, StringComparer.OrdinalIgnoreCase));

        logger.LogInformation(
            "Finished parallel stage-three enrichment with {Processed} processed interactions, {ContactsProcessed} processed contacts, {ContactsSkipped} skipped contacts, {Errors} errors, {RemainingInteractions} interactions remaining, and {RemainingContacts} contacts remaining.",
            result.Processed,
            result.ContactsProcessed,
            result.ContactsSkipped,
            result.Errors,
            remainingInteractionCount,
            remainingContactCount);

        return result;
    }

    /// <inheritdoc />
    public void Dispose() => interactionMutationGate.Dispose();

    /// <summary>
    /// Runs the interaction-filtering and enrichment pass over all collated interactions.
    /// </summary>
    private async Task<InteractionStageStats> EnrichInteractionsAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // Snapshot the current interaction queue up front so workers operate on a stable set of ids.
        var interactionIds = await dbContext.Interactions
            .AsNoTracking()
            .Where(interaction =>
                interaction.ProcessingState == ProcessingState.Collated &&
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
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        // Fan out one scoped worker per interaction and keep only run-level counters in this coordinator.
        await Parallel.ForEachAsync(
            interactionIds,
            options,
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

        // Emit one summary after the queue snapshot has been drained.
        logger.LogInformation(
            "Finished interaction enrichment with {Processed} processed interactions, {FilteredPrivate} private filters, {FilteredIrrelevant} irrelevant filters, {Errors} errors, and {Remaining} interactions remaining.",
            processed,
            filteredPrivate,
            filteredIrrelevant,
            errors,
            interactionIds.Count - processed);

        return new InteractionStageStats(processed, filteredPrivate, filteredIrrelevant, errors);
    }

    /// <summary>
    /// Runs the contact-enrichment pass after interaction enrichment has finished creating candidate contacts.
    /// </summary>
    private async Task<ContactStageStats> EnrichContactsAsync(ConcurrentDictionary<string, int> stats, CancellationToken cancellationToken)
    {
        // Contact enrichment starts only after interaction enrichment so any newly created contacts are visible here.
        var contactIds = await dbContext.Contacts
            .AsNoTracking()
            .Where(contact => contact.ProcessingState == ProcessingState.Provisional)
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
        var options = new ParallelOptions
        {
            MaxDegreeOfParallelism = MaxConcurrentWorkers,
            CancellationToken = cancellationToken,
        };

        // Run one scoped worker per contact while this service only aggregates run-wide counters.
        await Parallel.ForEachAsync(
            contactIds,
            options,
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

        // Log the queue outcome after all provisional contacts in this snapshot were attempted.
        logger.LogInformation(
            "Finished contact enrichment with {Processed} processed contacts, {Skipped} skipped contacts, {Errors} errors, and {Remaining} contacts remaining.",
            processed,
            skipped,
            errors,
            contactIds.Count - processed - skipped);

        return new ContactStageStats(processed, skipped, errors);
    }

    /// <summary>
    /// Counts the interactions that still remain in the stage-three queue.
    /// </summary>
    private Task<int> CountRemainingInteractionsAsync(CancellationToken cancellationToken) =>
        dbContext.Interactions.CountAsync(
            interaction =>
                interaction.ProcessingState == ProcessingState.Collated &&
                SourceReferenceParser.EnrichableInteractionTypes.Contains(interaction.Type),
            cancellationToken);

    /// <summary>
    /// Counts the contacts that still remain in the stage-three queue.
    /// </summary>
    private Task<int> CountRemainingContactsAsync(CancellationToken cancellationToken) =>
        dbContext.Contacts.CountAsync(contact => contact.ProcessingState == ProcessingState.Provisional, cancellationToken);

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
