using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Conversion;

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
