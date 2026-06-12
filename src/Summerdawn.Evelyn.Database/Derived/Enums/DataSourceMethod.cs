namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the production method that created a derived note or attribute.
/// </summary>
public enum DataSourceMethod
{
    /// <summary>
    /// Specifies data created or curated manually.
    /// </summary>
    Manual,

    /// <summary>
    /// Specifies data produced by deterministic code paths.
    /// </summary>
    Deterministic,

    /// <summary>
    /// Specifies data produced by an LLM-driven step.
    /// </summary>
    Llm,
}
