namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a derived interaction entity stored in the derived database.
/// </summary>
/// <param name="Id">Gets the unique identifier of the interaction.</param>
/// <param name="ProcessingState">Gets the current workflow state of the interaction.</param>
/// <param name="Type">Gets the interaction type.</param>
/// <param name="Title">Gets the short title of the interaction.</param>
/// <param name="Description">Gets the deterministic description of the interaction.</param>
/// <param name="Summary">Gets the enriched summary of the interaction.</param>
/// <param name="IsConfidential">Gets a value indicating whether the interaction is confidential.</param>
/// <param name="IsIrrelevant">Gets a value indicating whether the interaction is irrelevant for querying.</param>
/// <param name="StartedAtUtc">Gets the UTC timestamp when the interaction started.</param>
/// <param name="EndedAtUtc">Gets the UTC timestamp when the interaction ended.</param>
/// <param name="LocationText">Gets the human-readable location text of the interaction.</param>
/// <param name="SourceSystem">Gets the source system that produced the interaction.</param>
/// <param name="SourceEntityType">Gets the source entity type that produced the interaction.</param>
/// <param name="SourceEntityId">Gets the source entity identifier that produced the interaction.</param>
/// <param name="SourceReferenceJson">Gets the serialized source reference payload for the interaction.</param>
/// <param name="CreatedAtUtc">Gets the UTC timestamp when the interaction row was created.</param>
/// <param name="UpdatedAtUtc">Gets the UTC timestamp when the interaction row was last updated.</param>
public sealed record InteractionRecord(
    string Id,
    string ProcessingState,
    string Type,
    string? Title,
    string? Description,
    string? Summary,
    bool IsConfidential,
    bool IsIrrelevant,
    string? StartedAtUtc,
    string? EndedAtUtc,
    string? LocationText,
    string SourceSystem,
    string SourceEntityType,
    string SourceEntityId,
    string? SourceReferenceJson,
    string CreatedAtUtc,
    string UpdatedAtUtc);
