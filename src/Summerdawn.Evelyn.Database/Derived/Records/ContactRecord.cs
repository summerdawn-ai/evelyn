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
public sealed record ContactRecord(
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
    string UpdatedAtUtc);
