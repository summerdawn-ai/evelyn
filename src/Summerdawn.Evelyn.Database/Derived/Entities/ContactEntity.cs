using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a derived contact row and its related graph edges.
/// </summary>
[Table("Contact")]
public sealed class ContactEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    private DateTime? lastRollupUtc;

    /// <summary>
    /// Gets or sets the unique identifier of the contact.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the preferred display name of the contact.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the given name of the contact.
    /// </summary>
    public string? GivenName { get; set; }

    /// <summary>
    /// Gets or sets the family name of the contact.
    /// </summary>
    public string? FamilyName { get; set; }

    /// <summary>
    /// Gets or sets the primary company associated with the contact.
    /// </summary>
    public string? PrimaryCompany { get; set; }

    /// <summary>
    /// Gets or sets the primary title associated with the contact.
    /// </summary>
    public string? PrimaryTitle { get; set; }

    /// <summary>
    /// Gets or sets the derived summary of the contact.
    /// </summary>
    public string? Summary { get; set; }

    /// <summary>
    /// Gets or sets the interaction-derived relationship history with the contact.
    /// </summary>
    public string? History { get; set; }

    /// <summary>
    /// Gets or sets the derived relationship category for the contact.
    /// </summary>
    public ContactRelationship? Relationship { get; set; }

    /// <summary>
    /// Gets or sets the derived relationship strength for the contact.
    /// </summary>
    public RelationshipStrength? RelationshipStrength { get; set; }

    /// <summary>
    /// Gets the user-facing derived state of the contact.
    /// </summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public ContactState State { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the contact currently needs source-backed enrichment.
    /// </summary>
    public bool NeedsEnrichment { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp of the most recent completed contact rollup.
    /// </summary>
    public DateTime? LastRollupUtc
    {
        get => lastRollupUtc;
        set => lastRollupUtc = value is null ? null : UtcDateTimeConverter.NormalizeUtc(value.Value);
    }

    /// <summary>
    /// Gets or sets the method that produced the contact.
    /// </summary>
    [Required]
    public required DataSourceMethod SourceMethod { get; set; }

    /// <summary>
    /// Gets or sets the source classification that produced the contact.
    /// </summary>
    [Required]
    public required DataSourceKind SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the confidence score of the contact provenance.
    /// </summary>
    public double? SourceConfidence { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the contact exists.
    /// </summary>
    public string? SourceEvidence { get; set; }

    /// <summary>
    /// Gets or sets the stable source reference used to match this contact back to source-backed conversion output.
    /// </summary>
    public string? SourceReference { get; set; }

    /// <summary>
    /// Gets or sets the source version token used to decide whether conversion should update this contact.
    /// </summary>
    public string? SourceVersion { get; set; }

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
    /// Gets or sets the identity rows loaded for this contact.
    /// </summary>
    [InverseProperty(nameof(ContactIdentityEntity.Contact))]
    public ICollection<ContactIdentityEntity> Identities { get; set; } = [];

    /// <summary>
    /// Gets or sets the attribute rows loaded for this contact.
    /// </summary>
    [InverseProperty(nameof(ContactAttributeEntity.Contact))]
    public ICollection<ContactAttributeEntity> Attributes { get; set; } = [];

    /// <summary>
    /// Gets or sets the note rows loaded for this contact.
    /// </summary>
    [InverseProperty(nameof(ContactNoteEntity.Contact))]
    public ICollection<ContactNoteEntity> Notes { get; set; } = [];

    /// <summary>
    /// Returns a concise human-readable label for the contact.
    /// </summary>
    /// <returns>A log-friendly contact label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{(string.IsNullOrWhiteSpace(DisplayName) ? SourceKind : DisplayName)} [{Id}]";

    /// <inheritdoc />
    public override string ToString() =>
        $"Contact {{ DisplayName={DisplayName}, SourceKind={SourceKind}, SourceMethod={SourceMethod}, State={State}, NeedsEnrichment={NeedsEnrichment}, LastRollupUtc={LastRollupUtc:O}, Id={Id} }}";
}
