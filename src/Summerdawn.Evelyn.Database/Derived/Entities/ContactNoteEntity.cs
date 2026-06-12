using System.ComponentModel.DataAnnotations;
using System.ComponentModel.DataAnnotations.Schema;

namespace Summerdawn.Evelyn.Database.Derived.Entities;

/// <summary>
/// Represents a note attached to a derived contact.
/// </summary>
[Table("ContactNote")]
public sealed class ContactNoteEntity : IHasCreatedUtc, IHasLastUpdatedUtc
{
    /// <summary>
    /// Gets or sets the unique identifier of the contact note.
    /// </summary>
    [Key]
    [Required]
    public required string Id { get; set; }

    /// <summary>
    /// Gets or sets the identifier of the contact that owns the note.
    /// </summary>
    [Required]
    public required string ContactId { get; set; }

    /// <summary>
    /// Gets or sets the note type.
    /// </summary>
    [Required]
    public required NoteType Type { get; set; }

    /// <summary>
    /// Gets or sets the source category that produced the note.
    /// </summary>
    [Required]
    public required DataSourceKind SourceKind { get; set; }

    /// <summary>
    /// Gets or sets the method that produced the note.
    /// </summary>
    [Required]
    public required DataSourceMethod SourceMethod { get; set; }

    /// <summary>
    /// Gets or sets the note text.
    /// </summary>
    [Required]
    public required string Text { get; set; }

    /// <summary>
    /// Gets or sets the UTC timestamp when the note was observed or authored.
    /// </summary>
    public DateTime? ObservedUtc { get; set; }

    /// <summary>
    /// Gets or sets the confidence score of the note provenance.
    /// </summary>
    public double? SourceConfidence { get; set; }

    /// <summary>
    /// Gets or sets the evidence explaining why the note exists.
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
    /// Gets or sets the contact that owns this note.
    /// </summary>
    [ForeignKey(nameof(ContactId))]
    [InverseProperty(nameof(ContactEntity.Notes))]
    public ContactEntity Contact { get; set; } = null!;

    /// <summary>
    /// Returns a concise human-readable label for the contact note.
    /// </summary>
    /// <returns>A log-friendly contact-note label that keeps the identifier visible.</returns>
    public string ToDisplayString() => $"{Type}: {Text[..Math.Min(Text.Length, 40)]} [{Id}]";

    /// <inheritdoc />
    public override string ToString() => $"ContactNote {{ Type={Type}, ContactId={ContactId}, Id={Id} }}";
}
