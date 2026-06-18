using Summerdawn.Evelyn.Database.Derived;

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
    /// Gets an existing interaction-participant identity for one email/display-name pair or creates a sibling interaction-participant identity when needed.
    /// </summary>
    /// <param name="participantValue">The participant email address, LinkedIn profile URL, or <see langword="null"/> when no durable value is available.</param>
    /// <param name="displayName">The participant display name as it appeared in the source interaction.</param>
    /// <param name="sourceKind">The source classification that produced the participant evidence.</param>
    /// <param name="sourceMethod">The method that produced the participant evidence.</param>
    /// <param name="cancellationToken">Cancels identity lookup or creation.</param>
    /// <returns>The existing or newly created interaction-participant identity, or <see langword="null"/> when the input should be ignored.</returns>
    public Task<ContactIdentityEntity?> GetOrCreateInteractionParticipantIdentityAsync(string? participantValue, string? displayName, DataSourceKind sourceKind,
       DataSourceMethod sourceMethod, CancellationToken cancellationToken = default);

    /// <summary>
    /// Gets an existing interaction-mention identity for one interaction/name pair or creates a new unresolved mention identity when needed.
    /// </summary>
    /// <param name="interactionId">The interaction that contains the mention.</param>
    /// <param name="displayName">The mentioned display name as it appeared in the source interaction.</param>
    /// <param name="evidence">The short evidence describing where the mention came from.</param>
    /// <param name="sourceKind">The source classification that produced the mention evidence.</param>
    /// <param name="sourceMethod">The method that produced the mention evidence.</param>
    /// <param name="cancellationToken">Cancels identity lookup or creation.</param>
    /// <returns>The existing or newly created interaction-mention identity, or <see langword="null"/> when the input should be ignored.</returns>
    public Task<ContactIdentityEntity?> GetOrCreateInteractionMentionIdentityAsync(string interactionId, string? displayName, string? evidence,
       DataSourceKind sourceKind, DataSourceMethod sourceMethod, CancellationToken cancellationToken = default);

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
    [Obsolete("Use GetOrCreateInteractionParticipantIdentityAsync for conversion-stage interaction participants. This method is transitional and will be removed.")]
    public Task<ContactResolutionResult?> ResolveOrCreateAsync(string? emailAddress, string? displayName, string? linkedInProfileUrl, DataSourceKind sourceKind,
       DataSourceMethod sourceMethod, bool allowCreate = true, CancellationToken cancellationToken = default);
}
