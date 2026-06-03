using System.Globalization;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a first-class interaction-contact link with provenance.
/// </summary>
/// <param name="Id">Gets the unique identifier of the participation.</param>
/// <param name="InteractionId">Gets the identifier of the linked interaction.</param>
/// <param name="ContactId">Gets the identifier of the linked contact.</param>
/// <param name="LinkKind">Gets the kind of link between the interaction and the contact.</param>
/// <param name="SourceMethod">Gets the method that produced the participation link.</param>
/// <param name="Confidence">Gets the confidence score of the participation link.</param>
/// <param name="Evidence">Gets the evidence explaining why the participation exists.</param>
/// <param name="CreatedAtUtc">Gets the UTC timestamp when the participation row was created.</param>
/// <param name="UpdatedAtUtc">Gets the UTC timestamp when the participation row was last updated.</param>
public sealed record ParticipationRecord(
    string Id,
    string InteractionId,
    string ContactId,
    string LinkKind,
    string SourceMethod,
    double? Confidence,
    string? Evidence,
    string CreatedAtUtc,
    string UpdatedAtUtc)
{
    /// <summary>
    /// Creates a new participation record with generated persistence fields.
    /// </summary>
    /// <param name="interactionId">The identifier of the linked interaction.</param>
    /// <param name="contactId">The identifier of the linked contact.</param>
    /// <param name="linkKind">The kind of link between the interaction and the contact.</param>
    /// <param name="sourceMethod">The method that produced the participation link.</param>
    /// <param name="confidence">The confidence score of the participation link.</param>
    /// <param name="evidence">The evidence explaining why the participation exists.</param>
    /// <param name="timestampUtc">The timestamp to stamp onto the new row.</param>
    /// <returns>The newly created participation record.</returns>
    public static ParticipationRecord Create(
        string interactionId,
        string contactId,
        string linkKind,
        string sourceMethod,
        double? confidence,
        string? evidence,
        DateTimeOffset timestampUtc) =>
        new(
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            interactionId,
            contactId,
            linkKind,
            sourceMethod,
            confidence,
            evidence,
            FormatUtc(timestampUtc),
            FormatUtc(timestampUtc));

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
