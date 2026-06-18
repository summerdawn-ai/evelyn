using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a first-class interaction-contact link with provenance.
/// </summary>
[Table("Participation")]
public sealed class ParticipationEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the participation.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the linked interaction.
    /// </summary>
    [Required]
    public required string InteractionId { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the linked contact identity.
    /// </summary>
    [Required]
    public required string ContactIdentityId { get; set; }

    /// <summary>
    /// Gets or sets the method that produced the participation link.
    /// </summary>
    [Required]
    public required DataSourceMethod SourceMethod { get; set; }

    /// <summary>
    /// Gets or sets the source classification that produced the participation link.
    /// </summary>
    [Required]
    public required DataSourceKind SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the confidence score of the participation provenance.
    /// </summary>
    public double? SourceConfidence { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the participation exists.
    /// </summary>
    public string? SourceEvidence { get; set; }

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
    /// Gets or sets the linked interaction.
    /// </summary>
    [ForeignKey(nameof(InteractionId))]
    [InverseProperty(nameof(InteractionEntity.Participations))]
    public InteractionEntity Interaction { get; set; } = null!;

    /// <summary>
    /// Gets or sets the linked contact identity.
    /// </summary>
    [ForeignKey(nameof(ContactIdentityId))]
    [InverseProperty(nameof(ContactIdentityEntity.Participations))]
    public ContactIdentityEntity ContactIdentity { get; set; } = null!;

    /// <summary>
    /// Returns a concise human-readable label for the participation.
    /// </summary>
    /// <returns>A log-friendly participation label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{ContactIdentityId} -> {InteractionId} [{Id}]";

    /// <inheritdoc />
    public override string ToString() => $"Participation {{ SourceMethod={SourceMethod}, SourceKind={SourceKind}, ContactIdentityId={ContactIdentityId}, InteractionId={InteractionId}, Id={Id} }}";
}

