namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Captures the current per-table row counts and refinement queue sizes across Evelyn's databases.
/// </summary>
public sealed record AdminStatusResults(
    IReadOnlyDictionary<string, int> RawTables,
    IReadOnlyDictionary<string, int> DerivedTables,
    IReadOnlyDictionary<string, int> SharedTables,
    int InteractionsNeedingEnrichment,
    int ContactsNeedingEnrichment,
    int ContactIdentitiesNeedingDeduplication,
    int ContactsNeedingAttribution,
    int ContactsNeedingRollup);
