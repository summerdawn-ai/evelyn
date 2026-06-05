namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents the aggregate result of a stage-three enrichment run.
/// </summary>
/// <param name="Processed">
/// The number of interactions processed by the pipeline.
/// </param>
/// <param name="FilteredPrivate">
/// The number of interactions filtered out as private.
/// </param>
/// <param name="FilteredIrrelevant">
/// The number of interactions filtered out as irrelevant.
/// </param>
/// <param name="ContactsProcessed">
/// The number of contacts successfully enriched.
/// </param>
/// <param name="ContactsSkipped">
/// The number of contacts skipped because they lacked usable source material.
/// </param>
/// <param name="Errors">
/// The number of interactions that failed during enrichment.
/// </param>
/// <param name="Stats">
/// Gets per-type counters captured during the run.
/// </param>
public sealed record EnrichRunResult(
    int Processed, int FilteredPrivate, int FilteredIrrelevant, int ContactsProcessed, int ContactsSkipped, int Errors,
    IReadOnlyDictionary<string, int> Stats);
