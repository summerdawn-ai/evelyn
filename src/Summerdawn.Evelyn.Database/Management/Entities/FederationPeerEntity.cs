using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Management;

/// <summary>
/// Represents one federation peer agent that this Evelyn instance may query over A2A.
/// </summary>
[Table("FederationPeer")]
public sealed class FederationPeerEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the peer row.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the friendly name used to address the peer, for example the name of its owner.
    /// </summary>
    [Required]
    public required string Name { get; set; }

    /// <summary>
    /// Gets or sets the API key this instance presents when calling the peer.
    /// </summary>
    [Required]
    public required string ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the base URL of the peer A2A endpoint.
    /// </summary>
    [Required]
    public required string EndpointUrl { get; set; }

    /// <summary>
    /// Gets or sets the last known human-readable policy the peer granted to this instance.
    /// </summary>
    public string? PolicyText { get; set; }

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
    public override string ToString() => $"FederationPeer {{ Name={Name}, EndpointUrl={EndpointUrl}, Id={Id} }}";
}
