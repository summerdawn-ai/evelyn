using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Convert;
using Summerdawn.Evelyn.Database.Clean;
using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Coordinates stage-three enrichment for collated derived interactions.
/// </summary>
public sealed class EnrichService(
    IEvelynDerivedRepository derivedRepository,
    IEvelynCleanRepository cleanRepository,
    InteractionFilter filter,
    InteractionInputBuilder inputBuilder,
    InteractionEnricher enricher,
    IContactManager contactManager,
    IOptions<EvelynOptions> options,
    ILogger<EnrichService> logger) : IDisposable
{
    /// <summary>
    /// Runs the stage-three enrichment pipeline over all collated interactions in the derived database.
    /// </summary>
    /// <param name="rawDatabasePath">An optional override for the raw database path.</param>
    /// <param name="cancellationToken">A token to cancel the operation.</param>
    /// <returns>A summary of the enrichment run.</returns>
    public async Task<EnrichRunResult> RunAsync(
        string? rawDatabasePath = null,
        CancellationToken cancellationToken = default)
    {
        string effectiveRawDatabasePath = rawDatabasePath ?? options.Value.Enrichment.RawDatabasePath;
        var snapshot = await cleanRepository.LoadRawEnrichmentSnapshotAsync(
            effectiveRawDatabasePath,
            cancellationToken);

        await contactManager.InitializeAsync(cancellationToken);
        var interactions = await derivedRepository.LoadInteractionsForEnrichmentAsync(
            DerivedProcessingStates.Collated,
            cancellationToken);

        int processed = 0;
        int filteredPrivate = 0;
        int filteredIrrelevant = 0;
        int errors = 0;
        var stats = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

        foreach (var context in interactions)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var sourceRef = SourceReferenceParser.TryParse(context.Interaction.SourceReference);
            if (sourceRef is null)
            {
                continue;
            }

            try
            {
                string filterPrompt = inputBuilder.BuildFilterPrompt(context, sourceRef, snapshot);
                var filterResult = await filter.FilterAsync(filterPrompt, sourceRef.InteractionType, cancellationToken);
                var now = DateTimeOffset.UtcNow;

                if (filterResult.IsPrivate || filterResult.IsIrrelevant)
                {
                    await derivedRepository.UpdateInteractionFilterAsync(
                        context.Interaction.Id,
                        filterResult.IsPrivate,
                        filterResult.IsIrrelevant,
                        DerivedProcessingStates.Filtered,
                        now,
                        cancellationToken);

                    processed++;
                    IncrementStat(stats, $"Filtered:{sourceRef.InteractionType}");
                    if (filterResult.IsPrivate)
                    {
                        filteredPrivate++;
                    }

                    if (filterResult.IsIrrelevant)
                    {
                        filteredIrrelevant++;
                    }

                    continue;
                }

                var rawParticipants = inputBuilder.ExtractRawParticipants(sourceRef, snapshot);
                var linkedContactIds = new HashSet<string>(context.LinkedContactIds, StringComparer.Ordinal);
                string[] knownNames =
                [
                    .. context.LinkedContactNames,
                    .. rawParticipants
                        .Select(participant => participant.Name)
                        .Where(name => !string.IsNullOrWhiteSpace(name))
                        .Select(name => name!),
                ];
                var deterministicParticipations = await BuildDeterministicParticipationsAsync(
                    context.Interaction.Id,
                    rawParticipants,
                    linkedContactIds,
                    cancellationToken);
                if (deterministicParticipations.Count > 0)
                {
                    await derivedRepository.AddParticipationsAsync(deterministicParticipations, cancellationToken);
                }

                string enrichmentPrompt = inputBuilder.BuildEnrichmentPrompt(context, sourceRef, snapshot);
                var enrichment = await enricher.EnrichAsync(enrichmentPrompt, cancellationToken);
                var suggestedParticipations = await BuildSuggestedParticipationsAsync(
                    context.Interaction.Id,
                    enrichment.SuggestedContacts,
                    knownNames,
                    linkedContactIds,
                    cancellationToken);
                if (suggestedParticipations.Count > 0)
                {
                    await derivedRepository.AddParticipationsAsync(suggestedParticipations, cancellationToken);
                }

                await derivedRepository.SaveInteractionEnrichmentAsync(
                    context.Interaction.Id,
                    enrichment.Summary,
                    enrichment.Topics,
                    DerivedProcessingStates.Enriched,
                    now,
                    cancellationToken);

                // TODO: Contact enrichment — process provisional contacts, extract contact facts,
                // and plug in public-profile enrichment for resolved contacts later.
                processed++;
                IncrementStat(stats, sourceRef.InteractionType);
            }
            catch (Exception ex)
            {
                errors++;
                logger.LogError(ex, "Failed to enrich interaction {InteractionId}", context.Interaction.Id);
            }
        }

        return new EnrichRunResult(processed, filteredPrivate, filteredIrrelevant, errors, stats);
    }

    /// <summary>
    /// Disposes the owned filter and enricher components.
    /// </summary>
    public void Dispose()
    {
        filter.Dispose();
        enricher.Dispose();
    }

    /// <summary>
    /// Resolves directly observable raw participants into deterministic participation rows.
    /// </summary>
    private async Task<List<ParticipationRecord>> BuildDeterministicParticipationsAsync(
        string interactionId,
        IReadOnlyList<(string? Address, string? Name, string? LinkedInProfileUrl)> rawParticipants,
        ISet<string> linkedContactIds,
        CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationRecord>();
        var now = DateTimeOffset.UtcNow;

        foreach (var rawParticipant in rawParticipants)
        {
            var resolution = await contactManager.ResolveOrCreateAsync(
                rawParticipant.Address,
                rawParticipant.Name,
                rawParticipant.LinkedInProfileUrl,
                allowCreate: true,
                cancellationToken);
            if (resolution is null || !linkedContactIds.Add(resolution.Contact.Id))
            {
                continue;
            }

            string evidence = BuildDeterministicEvidence(rawParticipant, resolution.Evidence);
            participations.Add(
                ParticipationRecord.Create(
                    interactionId,
                    resolution.Contact.Id,
                    "Participant",
                    "Deterministic",
                    resolution.Confidence,
                    evidence,
                    now));
        }

        return participations;
    }

    /// <summary>
    /// Turns agent-suggested contacts into participation rows after duplicate suppression.
    /// </summary>
    private async Task<List<ParticipationRecord>> BuildSuggestedParticipationsAsync(
        string interactionId,
        IReadOnlyList<SuggestedContact> suggestedContacts,
        IReadOnlyList<string> knownNames,
        ISet<string> linkedContactIds,
        CancellationToken cancellationToken)
    {
        var participations = new List<ParticipationRecord>();
        var now = DateTimeOffset.UtcNow;

        foreach (var suggestedContact in suggestedContacts)
        {
            if (NameOverlaps(suggestedContact.Name, knownNames))
            {
                continue;
            }

            var resolution = await contactManager.ResolveOrCreateAsync(
                null,
                suggestedContact.Name,
                null,
                allowCreate: true,
                cancellationToken);
            if (resolution is null || !linkedContactIds.Add(resolution.Contact.Id))
            {
                continue;
            }

            participations.Add(
                ParticipationRecord.Create(
                    interactionId,
                    resolution.Contact.Id,
                    "Participant",
                    "Llm",
                    resolution.Confidence,
                    ConvertHeuristics.BestNonEmpty(
                        suggestedContact.Evidence,
                        $"Suggested by interaction enrichment for '{suggestedContact.Name}'."),
                    now));
        }

        return participations;
    }

    /// <summary>
    /// Appends the raw participant hint to the contact-resolution evidence when one is available.
    /// </summary>
    private static string BuildDeterministicEvidence(
        (string? Address, string? Name, string? LinkedInProfileUrl) participant,
        string resolutionEvidence)
    {
        string? participantHint = ConvertHeuristics.BestNonEmpty(participant.Name, participant.Address, participant.LinkedInProfileUrl);
        return participantHint is null
            ? resolutionEvidence
            : $"{resolutionEvidence} Source participant: {participantHint}.";
    }

    /// <summary>
    /// Increments an integer counter in the per-run statistics map.
    /// </summary>
    private static void IncrementStat(IDictionary<string, int> stats, string key) =>
        stats[key] = stats.TryGetValue(key, out int current) ? current + 1 : 1;

    /// <summary>
    /// Checks whether a suggested name overlaps an already known participant by normalized full, first, or last name.
    /// </summary>
    private static bool NameOverlaps(string? name, IEnumerable<string> candidateNames)
    {
        var nameKeys = BuildNameKeys(name);
        if (nameKeys.Count == 0)
        {
            return false;
        }

        var candidateKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (string candidate in candidateNames)
        {
            candidateKeys.UnionWith(BuildNameKeys(candidate));
        }

        return nameKeys.Overlaps(candidateKeys);
    }

    /// <summary>
    /// Expands one name into comparison keys used for overlap detection.
    /// </summary>
    private static HashSet<string> BuildNameKeys(string? name)
    {
        string normalized = ConvertHeuristics.NormalizeName(name);
        if (normalized.Length == 0)
        {
            return [];
        }

        string[] tokens = normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        var keys = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { normalized };
        if (tokens.Length > 0)
        {
            keys.Add(tokens[0]);
            keys.Add(tokens[^1]);
        }

        return keys;
    }
}
