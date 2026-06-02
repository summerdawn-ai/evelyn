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
    string UpdatedAtUtc);
