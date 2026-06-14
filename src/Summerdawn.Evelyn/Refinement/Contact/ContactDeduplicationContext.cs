using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents the evidence bundle sent to the contact-deduplication agent for one candidate.
/// </summary>
/// <param name="Candidate">The candidate contact under review.</param>
/// <param name="CandidateInteractions">The visible enriched interactions linked to the candidate.</param>
/// <param name="PossibleMatches">The bounded set of possible existing matches.</param>
/// <param name="MatchInteractions">The visible enriched interactions keyed by possible-match contact id.</param>
public sealed record ContactDeduplicationContext(ContactEntity Candidate, IReadOnlyList<InteractionEntity> CandidateInteractions, IReadOnlyList<ContactEntity> PossibleMatches,
    IReadOnlyDictionary<string, IReadOnlyList<InteractionEntity>> MatchInteractions);
