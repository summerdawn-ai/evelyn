using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the complete relationship assessment and attributes owned by contact rollup.
/// </summary>
/// <param name="History">The relationship history to retain.</param>
/// <param name="Relationship">The current relationship category.</param>
/// <param name="RelationshipStrength">The current relationship strength.</param>
/// <param name="Attributes">All contact attributes to retain for this source.</param>
public sealed record ContactRollupResult(string History, ContactRelationship Relationship, RelationshipStrength RelationshipStrength,
    IReadOnlyList<ContactEnrichmentAttribute> Attributes);
