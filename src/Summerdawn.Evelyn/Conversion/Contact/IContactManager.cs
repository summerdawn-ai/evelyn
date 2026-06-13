using Summerdawn.Evelyn.Database.Derived.Entities;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Resolves or creates contacts during stage-two conversion.
/// </summary>
public interface IContactManager
{
    /// <summary>
    /// Initializes the contact cache from the derived database.
    /// </summary>
    /// <param name="cancellationToken">Cancels cache initialization.</param>
    public Task InitializeAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets the current lookup index snapshot.
    /// </summary>
    /// <param name="cancellationToken">Cancels lookup-index loading.</param>
    /// <returns>The current lookup index snapshot.</returns>
    public Task<ContactLookupIndex> GetLookupIndexAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Resolves an existing contact or creates a provisional one from the supplied source evidence.
    /// </summary>
    /// <param name="emailAddress">The candidate email address.</param>
    /// <param name="displayName">The candidate display name.</param>
    /// <param name="linkedInProfileUrl">The candidate LinkedIn profile URL.</param>
    /// <param name="sourceKind">The source classification that produced the source evidence.</param>
    /// <param name="sourceMethod">The method that produced the source evidence.</param>
    /// <param name="allowCreate">Indicates whether a new provisional contact may be created when no match exists.</param>
    /// <param name="cancellationToken">Cancels contact resolution.</param>
    /// <returns>The resolved or created contact, or <see langword="null"/> when the input should be ignored.</returns>
    public Task<ContactResolutionResult?> ResolveOrCreateAsync(string? emailAddress, string? displayName, string? linkedInProfileUrl, DataSourceKind sourceKind,
        DataSourceMethod sourceMethod, bool allowCreate = true, CancellationToken cancellationToken = default);
}
