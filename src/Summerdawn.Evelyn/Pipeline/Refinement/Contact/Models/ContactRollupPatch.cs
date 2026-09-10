using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents a patch returned by the contact-rollup agent.
/// </summary>
/// <param name="History">The updated contact history text, or <see langword="null"/> when unchanged.</param>
/// <param name="Relationship">The updated contact relationship category, or <see langword="null"/> when unchanged.</param>
/// <param name="RelationshipStrength">The updated relationship-strength label, or <see langword="null"/> when unchanged.</param>
/// <param name="AttributesToAdd">The contact attributes to add.</param>
/// <param name="NotesToAdd">The contact notes to add.</param>
public sealed record ContactRollupPatch(string? History, ContactRelationship? Relationship, RelationshipStrength? RelationshipStrength,
    IReadOnlyList<ContactEnrichmentAttribute> AttributesToAdd, IReadOnlyList<ContactEnrichmentNote> NotesToAdd);

