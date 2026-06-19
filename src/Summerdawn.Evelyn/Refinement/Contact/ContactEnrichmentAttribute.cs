using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents one desired contact attribute returned by contact enrichment.
/// </summary>
/// <param name="Type">The broad attribute type.</param>
/// <param name="Value">The canonical attribute value.</param>
/// <param name="Relation">The normalized relation that explains how the contact relates to the value.</param>
/// <param name="ObservedUtc">The observed or stated UTC timestamp for the fact, when one is known.</param>
/// <param name="Stability">The expected stability of the fact.</param>
public sealed record ContactEnrichmentAttribute(AttributeType Type, string Value, string? Relation, DateTime? ObservedUtc, AttributeStability Stability);
