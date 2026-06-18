using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Conversion;

/// <summary>
/// Resolves interaction-scoped participant and mention identities during stage-two conversion and refinement.
/// </summary>
public interface IContactManager
{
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

}
