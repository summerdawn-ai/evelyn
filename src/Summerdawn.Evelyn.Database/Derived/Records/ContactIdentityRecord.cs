using System.Globalization;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a derived contact identity value such as an email address or profile URL.
/// </summary>
/// <param name="Id">Gets the unique identifier of the contact identity.</param>
/// <param name="ContactId">Gets the identifier of the contact that owns the identity.</param>
/// <param name="Kind">Gets the kind of identity, such as email address or profile URL.</param>
/// <param name="Value">Gets the identity value.</param>
/// <param name="SourceKind">Gets the source classification that produced the identity.</param>
/// <param name="IsPrimary">Gets a value indicating whether this is the primary identity of its kind.</param>
/// <param name="Confidence">Gets the confidence score of the identity mapping.</param>
/// <param name="Evidence">Gets the evidence explaining why the identity exists.</param>
/// <param name="CreatedAtUtc">Gets the UTC timestamp when the identity row was created.</param>
public sealed record ContactIdentityRecord(
    string Id,
    string ContactId,
    string Kind,
    string Value,
    string SourceKind,
    bool IsPrimary,
    double? Confidence,
    string? Evidence,
    string CreatedAtUtc)
{
    /// <summary>
    /// Creates a new contact identity record with a generated identifier.
    /// </summary>
    /// <param name="contactId">The identifier of the contact that owns the identity.</param>
    /// <param name="kind">The kind of identity.</param>
    /// <param name="value">The identity value.</param>
    /// <param name="sourceKind">The source classification that produced the identity.</param>
    /// <param name="isPrimary">Indicates whether this is the primary identity of its kind.</param>
    /// <param name="confidence">The confidence score of the identity mapping.</param>
    /// <param name="evidence">The evidence explaining why the identity exists.</param>
    /// <param name="timestampUtc">The timestamp to stamp onto the new row.</param>
    /// <returns>The newly created contact identity record.</returns>
    public static ContactIdentityRecord Create(
        string contactId,
        string kind,
        string value,
        string sourceKind,
        bool isPrimary,
        double? confidence,
        string? evidence,
        DateTimeOffset timestampUtc) =>
        new(
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            contactId,
            kind,
            value,
            sourceKind,
            isPrimary,
            confidence,
            evidence,
            FormatUtc(timestampUtc));

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
