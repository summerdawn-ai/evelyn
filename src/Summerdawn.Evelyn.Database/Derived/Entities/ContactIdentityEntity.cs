using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a contact identity — a specific, concrete way to identify a person in source data.
/// </summary>
/// <remarks>
/// A single contact can have multiple identities of different types (for example, an email address
/// and a LinkedIn profile URL that both belong to the same person). Identities carry their own
/// provenance and are the canonical link for participations.
///
/// <para>
/// An identity whose <see cref="ContactId"/> is <see langword="null"/> has not yet been resolved
/// to a contact. Such identities are excluded from query and rollup results until they are assigned.
/// Contact deduplication works by assigning or reassigning <see cref="ContactId"/> on the identity;
/// all participations follow automatically without any row migration.
/// </para>
/// </remarks>
[Table("ContactIdentity")]
public sealed class ContactIdentityEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    private DateTime? sourceCreatedUtc;

    /// <summary>
    /// Gets or sets the unique identifier of the contact identity.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the contact this identity has been resolved to, or
    /// <see langword="null"/> when the identity has not yet been assigned to a contact.
    /// </summary>
    public string? ContactId { get; set; }

    /// <summary>
    /// Gets or sets a human-readable display label for the identity.
    /// </summary>
    public string? DisplayName { get; set; }

    /// <summary>
    /// Gets or sets the type of identity, such as email address or profile URL.
    /// </summary>
    [Required]
    public required ContactIdentityType Type { get; set; }

    /// <summary>
    /// Gets or sets the identity value when the source provides one.
    /// </summary>
    public string? Value { get; set; }

    /// <summary>
    /// Gets or sets when this identity was created in the source system (not row lifetime).
    /// </summary>
    public DateTime? SourceCreatedUtc
    {
        get => sourceCreatedUtc;
        set => sourceCreatedUtc = value is null ? null : UtcDateTimeConverter.NormalizeUtc(value.Value);
    }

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
    /// Gets or sets the confidence score of the identity provenance.
    /// </summary>
    public double? SourceConfidence { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the identity exists.
    /// </summary>
    public string? SourceEvidence { get; set; }

    /// <summary>
    /// Gets or sets the stable source reference used to match this identity back to source-backed conversion output.
    /// </summary>
    public string? SourceReference { get; set; }

    /// <summary>
    /// Gets or sets the source version token used to decide whether conversion should update this identity.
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
    /// Gets or sets the contact this identity has been resolved to, if any.
    /// </summary>
    [ForeignKey(nameof(ContactId))]
    [InverseProperty(nameof(ContactEntity.Identities))]
    public ContactEntity? Contact { get; set; }

    /// <summary>
    /// Gets or sets the participation rows linked to this identity.
    /// </summary>
    [InverseProperty(nameof(ParticipationEntity.ContactIdentity))]
    public ICollection<ParticipationEntity> Participations { get; set; } = [];

    /// <summary>
    /// Returns a concise human-readable label for the contact identity.
    /// </summary>
    /// <returns>A log-friendly contact-identity label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{(string.IsNullOrWhiteSpace(Value) ? Type : $"{Type}: {Value}")} [{Id}]";

    /// <inheritdoc />
    public override string ToString() => $"ContactIdentity {{ Type={Type}, Value={Value}, SourceKind={SourceKind}, SourceMethod={SourceMethod}, ContactId={ContactId ?? "null"}, Id={Id} }}";
}
