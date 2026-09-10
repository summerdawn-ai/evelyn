using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents one desired contact note returned by contact enrichment.
/// </summary>
/// <param name="Type">The broad note type.</param>
/// <param name="Text">The note body.</param>
public sealed record ContactEnrichmentNote(NoteType Type, string Text);
