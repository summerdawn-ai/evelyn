namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Specifies the production method that created a derived note or attribute.
/// </summary>
public enum DataSourceMethod
{
    Manual,
    Deterministic,
    Llm,
}
