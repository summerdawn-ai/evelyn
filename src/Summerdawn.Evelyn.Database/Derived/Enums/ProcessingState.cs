namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the workflow state stored on contact and interaction rows.
/// </summary>
public enum ProcessingState
{
    /// <summary>
    /// Specifies a row that has been created but not yet finalized by later pipeline stages.
    /// </summary>
    Provisional,

    /// <summary>
    /// Specifies an interaction that has been collated and is waiting for enrichment review.
    /// </summary>
    Collated,

    /// <summary>
    /// Specifies an interaction that was reviewed and filtered out of query-ready results.
    /// </summary>
    Filtered,

    /// <summary>
    /// Specifies a row that has completed the relevant enrichment workflow.
    /// </summary>
    Enriched,
}
