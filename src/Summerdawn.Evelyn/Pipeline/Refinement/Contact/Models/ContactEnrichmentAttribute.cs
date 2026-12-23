using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents one desired contact attribute returned by contact enrichment or rollup.
/// </summary>
/// <param name="Type">The broad attribute type.</param>
/// <param name="Value">The canonical attribute value.</param>
/// <param name="Relation">The normalized relation that explains how the contact relates to the value.</param>
/// <param name="Stability">The expected stability of the fact.</param>
/// <param name="Evidence">The factual basis and its date, when known.</param>
/// <param name="Confidence">The estimated support for the claim from zero to one, when known.</param>
public sealed record ContactEnrichmentAttribute(AttributeType Type, string Value, string? Relation, AttributeStability Stability,
    string? Evidence = null, double? Confidence = null);
