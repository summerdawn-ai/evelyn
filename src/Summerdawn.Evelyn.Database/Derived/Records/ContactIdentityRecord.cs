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
    string CreatedAtUtc);
