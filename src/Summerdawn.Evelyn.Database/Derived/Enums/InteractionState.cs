namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Specifies the user-facing derived state shown for an interaction row.
/// </summary>
public enum InteractionState
{
    /// <summary>
    /// Indicates that the interaction still needs enrichment work.
    /// </summary>
    Draft,

    /// <summary>
    /// Indicates that the interaction was filtered for privacy or irrelevance.
    /// </summary>
    Filtered,

    /// <summary>
    /// Indicates that the interaction has completed the currently modeled enrichment work.
    /// </summary>
    Enriched,
}
