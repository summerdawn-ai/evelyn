namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the workflow state stored on contact and interaction rows.
/// </summary>
public enum ProcessingState
{
    Provisional,
    Collated,
    Filtered,
    Enriched,
}
