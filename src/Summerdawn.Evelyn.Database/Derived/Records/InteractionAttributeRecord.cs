using System.Globalization;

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
    string CreatedAtUtc)
{
    /// <summary>
    /// Creates a new interaction attribute record with generated persistence fields.
    /// </summary>
    /// <param name="interactionId">The identifier of the interaction that owns the attribute.</param>
    /// <param name="type">The attribute type.</param>
    /// <param name="value">The attribute value.</param>
    /// <param name="sourceMethod">The method that produced the attribute.</param>
    /// <param name="confidence">The confidence score of the attribute.</param>
    /// <param name="evidence">The evidence explaining why the attribute exists.</param>
    /// <param name="timestampUtc">The timestamp to stamp onto the new row.</param>
    /// <returns>The newly created interaction attribute.</returns>
    public static InteractionAttributeRecord Create(
        string interactionId,
        string type,
        string value,
        string? sourceMethod,
        double? confidence,
        string? evidence,
        DateTimeOffset timestampUtc) =>
        new(
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            interactionId,
            type,
            value,
            sourceMethod,
            confidence,
            evidence,
            FormatUtc(timestampUtc));

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
