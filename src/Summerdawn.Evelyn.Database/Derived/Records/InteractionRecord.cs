using System.Globalization;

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
/// <param name="SourceReference">Gets the opaque source reference used to reload the raw source later.</param>
/// <param name="CreatedAtUtc">Gets the UTC timestamp when the interaction row was created.</param>
/// <param name="UpdatedAtUtc">Gets the UTC timestamp when the interaction row was last updated.</param>
public record InteractionRecord(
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
    string SourceReference,
    string CreatedAtUtc,
    string UpdatedAtUtc)
{
    /// <summary>
    /// Creates a new interaction record with generated persistence fields.
    /// </summary>
    /// <param name="processingState">The initial workflow state of the interaction.</param>
    /// <param name="type">The interaction type.</param>
    /// <param name="title">The short title of the interaction.</param>
    /// <param name="description">The deterministic description of the interaction.</param>
    /// <param name="summary">The enriched summary of the interaction.</param>
    /// <param name="isConfidential">Indicates whether the interaction is confidential.</param>
    /// <param name="isIrrelevant">Indicates whether the interaction is irrelevant for querying.</param>
    /// <param name="startedAtUtc">The UTC timestamp when the interaction started.</param>
    /// <param name="endedAtUtc">The UTC timestamp when the interaction ended.</param>
    /// <param name="locationText">The human-readable location text of the interaction.</param>
    /// <param name="sourceReference">The opaque source reference used to reload the raw source later.</param>
    /// <param name="timestampUtc">The timestamp to stamp onto the new row.</param>
    /// <returns>The newly created interaction record.</returns>
    public static InteractionRecord Create(
        string processingState,
        string type,
        string? title,
        string? description,
        string? summary,
        bool isConfidential,
        bool isIrrelevant,
        string? startedAtUtc,
        string? endedAtUtc,
        string? locationText,
        string sourceReference,
        DateTimeOffset timestampUtc) =>
        new(
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            processingState,
            type,
            title,
            description,
            summary,
            isConfidential,
            isIrrelevant,
            startedAtUtc,
            endedAtUtc,
            locationText,
            sourceReference,
            FormatUtc(timestampUtc),
            FormatUtc(timestampUtc));

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
