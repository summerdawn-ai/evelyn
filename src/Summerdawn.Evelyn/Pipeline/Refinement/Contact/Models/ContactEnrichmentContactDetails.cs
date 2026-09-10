namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the desired canonical contact fields returned by contact enrichment.
/// </summary>
/// <param name="DisplayName">The best overall display name, when one should replace the current value.</param>
/// <param name="GivenName">The desired structured given name.</param>
/// <param name="FamilyName">The desired structured family name.</param>
/// <param name="PrimaryCompany">The desired current or primary company.</param>
/// <param name="PrimaryTitle">The desired current or primary title.</param>
public sealed record ContactEnrichmentContactDetails(string? DisplayName, string? GivenName, string? FamilyName, string? PrimaryCompany, string? PrimaryTitle)
{
    /// <summary>
    /// Gets a value indicating whether any canonical contact field was supplied.
    /// </summary>
    public bool HasAnyValue =>
        !string.IsNullOrWhiteSpace(DisplayName) ||
        GivenName is not null ||
        FamilyName is not null ||
        PrimaryCompany is not null ||
        PrimaryTitle is not null;
}
