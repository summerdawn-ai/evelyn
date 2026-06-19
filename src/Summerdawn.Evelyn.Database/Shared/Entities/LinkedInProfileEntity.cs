using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Shared;

/// <summary>
/// Represents one cached public LinkedIn profile payload stored in the shared database.
/// </summary>
[Table("LinkedInProfile")]
public sealed class LinkedInProfileEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the cached profile row.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the public LinkedIn profile URL.
    /// </summary>
    [Required]
    public required string LinkedInProfileUrl { get; set; }

    /// <summary>
    /// Gets or sets the provider identifier that produced the cached profile.
    /// </summary>
    [Required]
    public required string SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the cached normalized profile JSON, or the JSON literal <c>null</c> for a tombstone.
    /// </summary>
    [Required]
    public required string ProfileJson { get; set; }

    /// <summary>
    /// Gets or sets the cached raw provider response JSON.
    /// </summary>
    [Required]
    public required string RawResponseJson { get; set; }

    /// <summary>
    /// Gets the UTC timestamp when the entity row was created.
    /// </summary>
    [Required]
    public DateTime CreatedUtc { get; private set; }

    /// <summary>
    /// Gets the UTC timestamp when the entity row was last updated.
    /// </summary>
    [Required]
    public DateTime LastUpdatedUtc { get; private set; }

    /// <summary>
    /// Returns a concise human-readable label for the cached LinkedIn profile row.
    /// </summary>
    /// <returns>A log-friendly LinkedIn-profile label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{(string.IsNullOrWhiteSpace(LinkedInProfileUrl) ? SourceKind : LinkedInProfileUrl)} [{Id}]";

    /// <inheritdoc />
    public override string ToString() => $"LinkedInProfile {{ LinkedInProfileUrl={LinkedInProfileUrl}, SourceKind={SourceKind}, Id={Id} }}";
}
