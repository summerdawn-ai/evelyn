using Summerdawn.Evelyn.Database.Derived;

namespace Summerdawn.Evelyn.Refinement;

/// <summary>
/// Represents one desired contact note returned by contact enrichment.
/// </summary>
/// <param name="Type">The broad note type.</param>
/// <param name="Text">The note body.</param>
/// <param name="ObservedUtc">The observed or authored UTC timestamp for the note, when one is known.</param>
public sealed record ContactEnrichmentNote(NoteType Type, string Text, DateTime? ObservedUtc);
