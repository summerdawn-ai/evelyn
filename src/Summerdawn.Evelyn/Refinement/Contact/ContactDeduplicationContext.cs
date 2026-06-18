using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents the evidence bundle sent to the contact-deduplication agent for one candidate.
/// </summary>
/// <param name="CandidateIdentity">The unresolved identity under review.</param>
/// <param name="CandidateInteractions">The visible enriched interactions linked to that identity.</param>
public sealed record ContactDeduplicationContext(ContactIdentityEntity CandidateIdentity, IReadOnlyList<InteractionEntity> CandidateInteractions);
