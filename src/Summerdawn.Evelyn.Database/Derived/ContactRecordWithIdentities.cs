namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a derived contact together with its currently known identities.
/// </summary>
public sealed record ContactRecordWithIdentities(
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
    string UpdatedAtUtc,
    IReadOnlyList<ContactIdentityRecord> Identities)
    : ContactRecord(
        Id,
        ProcessingState,
        SourceKind,
        DisplayName,
        GivenName,
        FamilyName,
        PrimaryCompany,
        PrimaryTitle,
        Category,
        StrengthScore,
        StrengthLabel,
        Summary,
        Notes,
        CreatedAtUtc,
        UpdatedAtUtc)
{
    /// <summary>
    /// Creates a wrapped contact from a persisted contact row and its identities.
    /// </summary>
    /// <param name="contact">The base contact record.</param>
    /// <param name="identities">The identities associated with the contact.</param>
    /// <returns>The wrapped contact record.</returns>
    public static ContactRecordWithIdentities Create(
        ContactRecord contact,
        IReadOnlyList<ContactIdentityRecord> identities) =>
        new(
            contact.Id,
            contact.ProcessingState,
            contact.SourceKind,
            contact.DisplayName,
            contact.GivenName,
            contact.FamilyName,
            contact.PrimaryCompany,
            contact.PrimaryTitle,
            contact.Category,
            contact.StrengthScore,
            contact.StrengthLabel,
            contact.Summary,
            contact.Notes,
            contact.CreatedAtUtc,
            contact.UpdatedAtUtc,
            identities);
}
