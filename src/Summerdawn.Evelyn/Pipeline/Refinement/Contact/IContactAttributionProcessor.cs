namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Infers whether one contact should gain one likely first-event participation.
/// </summary>
public interface IContactAttributionProcessor
{
    /// <summary>
    /// Reviews one contact-attribution candidate and returns the structured decision.
    /// </summary>
    public Task<ContactAttributionDecision> AttributeAsync(ContactAttributionContext context, CancellationToken cancellationToken = default);
}
