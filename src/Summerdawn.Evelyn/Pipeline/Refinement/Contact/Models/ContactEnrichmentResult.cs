namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the structured desired state returned by the contact-enrichment agent.
/// </summary>
/// <param name="Contact">The desired canonical contact fields.</param>
/// <param name="Summary">The objective contact summary, when one could be inferred.</param>
/// <param name="Attributes">The desired contact-enrichment-owned attributes.</param>
/// <param name="Notes">The desired contact-enrichment-owned notes.</param>
public sealed record ContactEnrichmentResult(ContactEnrichmentContactDetails Contact, string? Summary, IReadOnlyList<ContactEnrichmentAttribute> Attributes,
    IReadOnlyList<ContactEnrichmentNote> Notes)
{
    /// <summary>
    /// Gets a value indicating whether the result contains any desired output.
    /// </summary>
    public bool HasAnyValue => Contact.HasAnyValue || !string.IsNullOrWhiteSpace(Summary) || Attributes.Count > 0 || Notes.Count > 0;
}
