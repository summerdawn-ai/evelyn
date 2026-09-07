using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Management;

/// <summary>
/// Represents one approved federation grant for an external caller.
/// </summary>
[Table("FederationGrant")]
public sealed class FederationGrantEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the federation grant.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the friendly name of the federation grant, for example the name of the person it was granted to.
    /// </summary>
    [Required]
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets the API key that identifies the external caller for this federation grant.
    /// </summary>
    [Required]
    public required string ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the approved human-readable policy text that describes what the federation grant allows.
    /// </summary>
    [Required]
    public required string PolicyText { get; set; }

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

    /// <inheritdoc />
    public override string ToString() => $"FederationGrant {{ Name={Name}, Id={Id} }}";
}
