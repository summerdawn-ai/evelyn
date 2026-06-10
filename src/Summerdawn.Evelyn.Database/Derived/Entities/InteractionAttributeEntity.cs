using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Represents an attribute attached to a derived interaction.
/// </summary>
[Table("InteractionAttribute")]
public sealed class InteractionAttributeEntity : IHasCreatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the interaction attribute.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the interaction that owns the attribute.
    /// </summary>
    [Required]
    public required string InteractionId { get; set; }

    /// <summary>
    /// Gets or sets the attribute type.
    /// </summary>
    [Required]
    public required string Type { get; set; }

    /// <summary>
    /// Gets or sets the attribute value.
    /// </summary>
    [Required]
    public required string Value { get; set; }

    /// <summary>
    /// Gets or sets the method that produced the attribute.
    /// </summary>
    public string? SourceMethod { get; set; }

    /// <summary>
    /// Gets or sets the confidence score of the attribute.
    /// </summary>
    public double? Confidence { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the attribute exists.
    /// </summary>
    public string? Evidence { get; set; }

    /// <summary>
    /// Gets the UTC timestamp when the entity row was created.
    /// </summary>
    [Required]
    public string CreatedUtc { get; private set; } = null!;

    /// <summary>
    /// Gets or sets the interaction that owns this attribute.
    /// </summary>
    [ForeignKey(nameof(InteractionId))]
    [InverseProperty(nameof(Entities.InteractionEntity.Attributes))]
    public InteractionEntity Interaction { get; set; } = null!;

    /// <summary>
    /// Returns a concise human-readable label for the interaction attribute.
    /// </summary>
    /// <returns>A log-friendly interaction-attribute label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{(string.IsNullOrWhiteSpace(Value) ? Type : $"{Type}: {Value}")} [{Id}]";

    /// <inheritdoc />
    public override string ToString() => $"InteractionAttribute {{ Type={Type}, Value={Value}, InteractionId={InteractionId}, Id={Id} }}";
}
