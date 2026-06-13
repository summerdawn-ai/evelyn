namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the user-facing derived state shown for a contact row.
/// </summary>
public enum ContactState
{
    /// <summary>
    /// Indicates that the contact still needs source-backed enrichment work.
    /// </summary>
    Draft,

    /// <summary>
    /// Indicates that the contact still needs canonical deduplication.
    /// </summary>
    Provisional,

    /// <summary>
    /// Indicates that the contact has a source-backed profile result but still needs interaction rollup.
    /// </summary>
    Enriched,

    /// <summary>
    /// Indicates that the contact has completed the currently modeled worker pipeline.
    /// </summary>
    RolledUp,
}
