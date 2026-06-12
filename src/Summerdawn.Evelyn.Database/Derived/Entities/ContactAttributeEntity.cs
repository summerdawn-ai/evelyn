using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Represents an attribute attached to a derived contact.
/// </summary>
[Table("ContactAttribute")]
public sealed class ContactAttributeEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the contact attribute.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the contact that owns the attribute.
    /// </summary>
    [Required]
    public required string ContactId { get; set; }

    /// <summary>
    /// Gets or sets the attribute type.
    /// </summary>
    [Required]
    public required AttributeType Type { get; set; }

    /// <summary>
    /// Gets or sets the attribute value.
    /// </summary>
    [Required]
    public required string Value { get; set; }

    /// <summary>
    /// Gets or sets the normalized relation that explains how the owner relates to the value.
    /// </summary>
    public string? Relation { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the fact was observed or stated.
    /// </summary>
    public DateTime? ObservedUtc { get; set; }

    /// <summary>
    /// Gets or sets the expected stability of the attribute fact.
    /// </summary>
    [Required]
    public required AttributeStability Stability { get; set; }

    /// <summary>
    /// Gets or sets the source category that produced the attribute.
    /// </summary>
    [Required]
    public required DataSourceKind SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the method that produced the attribute.
    /// </summary>
    [Required]
    public required DataSourceMethod SourceMethod { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the attribute exists.
    /// </summary>
    public string? SourceEvidence { get; set; }

    /// <summary>
    /// Gets or sets the confidence score of the attribute.
    /// </summary>
    public double? SourceConfidence { get; set; }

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
    /// Gets or sets the contact that owns this attribute.
    /// </summary>
    [ForeignKey(nameof(ContactId))]
    [InverseProperty(nameof(Entities.ContactEntity.Attributes))]
    public ContactEntity Contact { get; set; } = null!;

    /// <summary>
    /// Returns a concise human-readable label for the contact attribute.
    /// </summary>
    /// <returns>A log-friendly contact-attribute label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{(string.IsNullOrWhiteSpace(Value) ? Type : $"{Type}: {Value}")} [{Id}]";

    /// <inheritdoc />
    public override string ToString() => $"ContactAttribute {{ Type={Type}, Relation={Relation}, Value={Value}, ContactId={ContactId}, Id={Id} }}";
}
