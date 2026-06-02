namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents an attribute attached to a derived interaction, such as a topic tag.
/// </summary>
/// <param name="Id">Gets the unique identifier of the interaction attribute.</param>
/// <param name="InteractionId">Gets the identifier of the interaction that owns the attribute.</param>
/// <param name="Type">Gets the attribute type.</param>
/// <param name="Value">Gets the attribute value.</param>
/// <param name="SourceMethod">Gets the method that produced the attribute.</param>
/// <param name="Confidence">Gets the confidence score of the attribute.</param>
/// <param name="Evidence">Gets the evidence explaining why the attribute exists.</param>
/// <param name="CreatedAtUtc">Gets the UTC timestamp when the attribute row was created.</param>
public sealed record InteractionAttributeRecord(
    string Id,
    string InteractionId,
    string Type,
    string Value,
    string? SourceMethod,
    double? Confidence,
    string? Evidence,
    string CreatedAtUtc);
