using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived;

/// <summary>
/// Represents a derived interaction row and its related graph edges.
/// </summary>
[Table("Interaction")]
public sealed class InteractionEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    private DateTime? startedAtUtc;
    private DateTime? endedAtUtc;

    /// <summary>
    /// Gets or sets the unique identifier of the interaction.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the interaction type.
    /// </summary>
    [Required]
    public required InteractionType Type { get; set; }

    /// <summary>
    /// Gets or sets the short title of the interaction.
    /// </summary>
    public string? Title { get; set; }

    /// <summary>
    /// Gets or sets the deterministic description of the interaction.
    /// </summary>
    public string? Description { get; set; }

    /// <summary>
    /// Gets or sets the enriched summary of the interaction.
    /// </summary>
    public string? Summary { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the interaction is confidential.
    /// </summary>
    public bool IsConfidential { get; set; }

    /// <summary>
    /// Gets or sets a value indicating whether the interaction is irrelevant for querying.
    /// </summary>
    public bool IsIrrelevant { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the interaction started.
    /// </summary>
    public DateTime? StartedAtUtc
    {
        get => startedAtUtc;
        set => startedAtUtc = value is null ? null : UtcDateTimeConverter.NormalizeUtc(value.Value);
    }

    /// <summary>
    /// Gets or sets the UTC timestamp when the interaction ended.
    /// </summary>
    public DateTime? EndedAtUtc
    {
        get => endedAtUtc;
        set => endedAtUtc = value is null ? null : UtcDateTimeConverter.NormalizeUtc(value.Value);
    }

    /// <summary>
    /// Gets the user-facing derived state of the interaction.
    /// </summary>
    [DatabaseGenerated(DatabaseGeneratedOption.Computed)]
    public InteractionState State { get; private set; }

    /// <summary>
    /// Gets or sets a value indicating whether the interaction currently needs enrichment.
    /// </summary>
    public bool NeedsEnrichment { get; set; }

    /// <summary>
    /// Gets or sets the method that produced the interaction.
    /// </summary>
    [Required]
    public required DataSourceMethod SourceMethod { get; set; }

    /// <summary>
    /// Gets or sets the source classification that produced the interaction.
    /// </summary>
    [Required]
    public required DataSourceKind SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the confidence score of the interaction provenance.
    /// </summary>
    public double? SourceConfidence { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the interaction exists.
    /// </summary>
    public string? SourceEvidence { get; set; }

    /// <summary>
    /// Gets or sets the source reference payload used to reload the raw source later.
    /// </summary>
    [Required]
    public required string SourceReference { get; set; }

    /// <summary>
    /// Gets or sets the source version token used to decide whether conversion should update this interaction.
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
    /// Gets or sets the participation rows loaded for this interaction.
    /// </summary>
    [InverseProperty(nameof(ParticipationEntity.Interaction))]
    public ICollection<ParticipationEntity> Participations { get; set; } = [];

    /// <summary>
    /// Gets or sets the attribute rows loaded for this interaction.
    /// </summary>
    [InverseProperty(nameof(InteractionAttributeEntity.Interaction))]
    public ICollection<InteractionAttributeEntity> Attributes { get; set; } = [];

    /// <summary>
    /// Gets or sets the note rows loaded for this interaction.
    /// </summary>
    [InverseProperty(nameof(InteractionNoteEntity.Interaction))]
    public ICollection<InteractionNoteEntity> Notes { get; set; } = [];

    /// <summary>
    /// Returns a concise human-readable label for the interaction.
    /// </summary>
    /// <returns>A log-friendly interaction label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{(string.IsNullOrWhiteSpace(Title) ? Type : $"'{Title}'")} [{Id}]";

    /// <inheritdoc />
    public override string ToString() =>
        $"Interaction {{ Type={Type}, SourceKind={SourceKind}, SourceMethod={SourceMethod}, Title={Title}, State={State}, NeedsEnrichment={NeedsEnrichment}, Id={Id} }}";
}
