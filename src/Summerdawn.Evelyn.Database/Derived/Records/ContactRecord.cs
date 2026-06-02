using System.Globalization;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a derived contact entity stored in the derived database.
/// </summary>
/// <param name="Id">Gets the unique identifier of the contact.</param>
/// <param name="ProcessingState">Gets the current workflow state of the contact.</param>
/// <param name="SourceKind">Gets the source classification that produced the contact.</param>
/// <param name="DisplayName">Gets the preferred display name of the contact.</param>
/// <param name="GivenName">Gets the given name of the contact.</param>
/// <param name="FamilyName">Gets the family name of the contact.</param>
/// <param name="PrimaryCompany">Gets the primary company associated with the contact.</param>
/// <param name="PrimaryTitle">Gets the primary title associated with the contact.</param>
/// <param name="Category">Gets the derived category of the contact.</param>
/// <param name="StrengthScore">Gets the derived relationship strength score.</param>
/// <param name="StrengthLabel">Gets the derived relationship strength label.</param>
/// <param name="Summary">Gets the derived summary of the contact.</param>
/// <param name="Notes">Gets the user-authored or imported notes for the contact.</param>
/// <param name="CreatedAtUtc">Gets the UTC timestamp when the contact row was created.</param>
/// <param name="UpdatedAtUtc">Gets the UTC timestamp when the contact row was last updated.</param>
public record ContactRecord(
    string Id,
    string ProcessingState,
    string SourceKind,
    string DisplayName,
    string? GivenName,
    string? FamilyName,
    string? PrimaryCompany,
    string? PrimaryTitle,
    string? Category,
    double? StrengthScore,
    string? StrengthLabel,
    string? Summary,
    string? Notes,
    string CreatedAtUtc,
    string UpdatedAtUtc)
{
    /// <summary>
    /// Creates a new contact record with generated persistence fields.
    /// </summary>
    /// <param name="processingState">The initial workflow state of the contact.</param>
    /// <param name="sourceKind">The source classification that produced the contact.</param>
    /// <param name="displayName">The preferred display name of the contact.</param>
    /// <param name="givenName">The given name of the contact.</param>
    /// <param name="familyName">The family name of the contact.</param>
    /// <param name="primaryCompany">The primary company associated with the contact.</param>
    /// <param name="primaryTitle">The primary title associated with the contact.</param>
    /// <param name="category">The derived category of the contact.</param>
    /// <param name="strengthScore">The derived relationship strength score.</param>
    /// <param name="strengthLabel">The derived relationship strength label.</param>
    /// <param name="summary">The derived summary of the contact.</param>
    /// <param name="notes">The user-authored or imported notes for the contact.</param>
    /// <param name="timestampUtc">The timestamp to stamp onto the new row.</param>
    /// <returns>The newly created contact record.</returns>
    public static ContactRecord Create(
        string processingState,
        string sourceKind,
        string displayName,
        string? givenName,
        string? familyName,
        string? primaryCompany,
        string? primaryTitle,
        string? category,
        double? strengthScore,
        string? strengthLabel,
        string? summary,
        string? notes,
        DateTimeOffset timestampUtc) =>
        new(
            Guid.NewGuid().ToString("N", CultureInfo.InvariantCulture),
            processingState,
            sourceKind,
            displayName,
            givenName,
            familyName,
            primaryCompany,
            primaryTitle,
            category,
            strengthScore,
            strengthLabel,
            summary,
            notes,
            FormatUtc(timestampUtc),
            FormatUtc(timestampUtc));

    private static string FormatUtc(DateTimeOffset value) =>
        value.ToUniversalTime().ToString("yyyy-MM-ddTHH:mm:ssZ", CultureInfo.InvariantCulture);
}
