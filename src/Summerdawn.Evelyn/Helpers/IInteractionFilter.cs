namespace Summerdawn.Evelyn;

/// <summary>
/// Determines whether a converted interaction is worth keeping and which participant candidates remain meaningful.
/// </summary>
public interface IInteractionFilter
{
    /// <summary>
    /// Determines whether the interaction should continue through normal enrichment or be stored as irrelevant.
    /// </summary>
    public InteractionFilterResult Evaluate(InteractionFilterCandidate candidate);

    /// <summary>
    /// Returns the observed participants that are still meaningful after self, automated, and placeholder filtering.
    /// </summary>
    public IReadOnlyList<InteractionFilterParticipant> GetMeaningfulParticipants(InteractionFilterCandidate candidate);
}
