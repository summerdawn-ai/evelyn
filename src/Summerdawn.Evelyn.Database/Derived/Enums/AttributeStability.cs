namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the expected stability of an attribute fact.
/// </summary>
public enum AttributeStability
{
    /// <summary>
    /// Indicates a short-lived fact that may change quickly.
    /// </summary>
    Transient,

    /// <summary>
    /// Indicates a fact that is expected to persist for a meaningful period but may still change.
    /// </summary>
    Durable,

    /// <summary>
    /// Indicates a fact that is expected to remain effectively stable over time.
    /// </summary>
    Permanent,
}
