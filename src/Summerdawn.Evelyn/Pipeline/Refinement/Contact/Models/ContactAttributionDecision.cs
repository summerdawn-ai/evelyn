namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents the structured result returned by the contact-attribution agent.
/// </summary>
/// <param name="InteractionId">The chosen interaction id, or <see langword="null"/> when no event should be inferred.</param>
/// <param name="Confidence">The model confidence for the inference, if any.</param>
/// <param name="Evidence">The short factual rationale for the decision.</param>
public sealed record ContactAttributionDecision(string? InteractionId, double? Confidence, string? Evidence);
