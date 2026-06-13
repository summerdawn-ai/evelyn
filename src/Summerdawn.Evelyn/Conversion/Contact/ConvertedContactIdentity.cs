using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Represents one converted contact identity together with the observed source timestamp that seeded it.
/// </summary>
public sealed class ConvertedContactIdentity
{
    /// <summary>
    /// Gets or sets the contact identity entity to persist.
    /// </summary>
    public required ContactIdentityEntity Identity { get; init; }

    /// <summary>
    /// Gets or sets the UTC timestamp observed in the source data for this identity.
    /// </summary>
    public required string SourceObservedUtc { get; init; }
}
