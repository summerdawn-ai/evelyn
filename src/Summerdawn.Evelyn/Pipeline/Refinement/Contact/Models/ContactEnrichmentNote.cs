using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents one desired contact note returned by contact enrichment.
/// </summary>
/// <param name="Type">The broad note type.</param>
/// <param name="Text">The note body.</param>
public sealed record ContactEnrichmentNote(NoteType Type, string Text)
{
    /// <summary>
    /// Gets the factual basis for the note, including the evidence date when known.
    /// </summary>
    public string? Evidence { get; init; }

    /// <summary>
    /// Gets the agent's confidence in the note on a scale from zero to one, when known.
    /// </summary>
    public double? Confidence { get; init; }
}
