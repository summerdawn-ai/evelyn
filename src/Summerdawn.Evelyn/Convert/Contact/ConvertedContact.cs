using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Convert;

/// <summary>
/// Represents one converted contact graph before it is persisted to the derived database.
/// </summary>
public sealed class ConvertedContact
{
    /// <summary>
    /// Gets or sets the contact entity to persist.
    /// </summary>
    public required ContactEntity Contact { get; init; }

    /// <summary>
    /// Gets or sets the converted identities that belong to the contact.
    /// </summary>
    public required IReadOnlyList<ConvertedContactIdentity> Identities { get; init; }
}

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
