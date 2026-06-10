namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Represents an entity whose row-creation timestamp is managed by EF Core.
/// </summary>
public interface IHasCreatedUtc
{
    /// <summary>
    /// Gets the UTC timestamp when the entity row was created.
    /// </summary>
    public DateTime CreatedUtc { get; }
}
