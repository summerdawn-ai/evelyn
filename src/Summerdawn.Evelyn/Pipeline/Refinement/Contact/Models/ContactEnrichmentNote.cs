using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents one desired contact note returned by contact enrichment.
/// </summary>
/// <param name="Type">The broad note type.</param>
/// <param name="Text">The note body.</param>
/// <param name="Evidence">The factual basis and its date, when known.</param>
/// <param name="Confidence">The estimated support for the claim from zero to one, when known.</param>
public sealed record ContactEnrichmentNote(NoteType Type, string Text, string? Evidence = null, double? Confidence = null);
