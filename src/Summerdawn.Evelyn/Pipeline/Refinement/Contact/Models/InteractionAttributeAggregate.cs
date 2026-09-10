using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents one grouped interaction-attribute value used as rollup evidence.
/// </summary>
/// <param name="Type">The attribute type.</param>
/// <param name="Value">The attribute value.</param>
/// <param name="Relation">The optional relation.</param>
/// <param name="Occurrences">The number of occurrences across visible interactions.</param>
public sealed record InteractionAttributeAggregate(AttributeType Type, string Value, string? Relation, int Occurrences);

