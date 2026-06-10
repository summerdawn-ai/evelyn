namespace Summerdawn.Evelyn.Database;

/// <summary>
/// Represents an entity whose row-update timestamp is managed by EF Core.
/// </summary>
public interface IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets the UTC timestamp when the entity row was last updated.
    /// </summary>
    public DateTime LastUpdatedUtc { get; }
}
