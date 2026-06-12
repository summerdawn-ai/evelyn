using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Represents a derived contact identity row.
/// </summary>
[Table("ContactIdentity")]
public sealed class ContactIdentityEntity : IHasCreatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the contact identity.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the contact that owns the identity.
    /// </summary>
    [Required]
    public required string ContactId { get; set; }

    /// <summary>
    /// Gets or sets the type of identity, such as email address or profile URL.
    /// </summary>
    [Required]
    public required ContactIdentityType Type { get; set; }

    /// <summary>
    /// Gets or sets the identity value.
    /// </summary>
    [Required]
    public required string Value { get; set; }

    /// <summary>
    /// Gets or sets the method that produced the identity.
    /// </summary>
    [Required]
    public required DataSourceMethod SourceMethod { get; set; }

    /// <summary>
    /// Gets or sets the source classification that produced the identity.
    /// </summary>
    [Required]
    public required DataSourceKind SourceKind { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether this is the primary identity of its kind.
    /// </summary>
    public bool IsPrimary { get; set; }

    /// <summary>
    /// Gets or sets the confidence score of the identity provenance.
    /// </summary>
    public double? SourceConfidence { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the identity exists.
    /// </summary>
    public string? SourceEvidence { get; set; }

    /// <summary>
    /// Gets the UTC timestamp when the entity row was created.
    /// </summary>
    [Required]
    public DateTime CreatedUtc { get; private set; }

    /// <summary>
    /// Gets or sets the contact that owns this identity.
    /// </summary>
    [ForeignKey(nameof(ContactId))]
    [InverseProperty(nameof(Entities.ContactEntity.Identities))]
    public ContactEntity Contact { get; set; } = null!;

    /// <summary>
    /// Returns a concise human-readable label for the contact identity.
    /// </summary>
    /// <returns>A log-friendly contact-identity label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{(string.IsNullOrWhiteSpace(Value) ? Type : $"{Type}: {Value}")} [{Id}]";

    /// <inheritdoc />
    public override string ToString() => $"ContactIdentity {{ Type={Type}, Value={Value}, SourceKind={SourceKind}, SourceMethod={SourceMethod}, ContactId={ContactId}, Id={Id} }}";
}
