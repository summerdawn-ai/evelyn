namespace Summerdawn.Evelyn.Pipeline.Refinement;

/// <summary>
/// Represents an interaction mention suggested by the interaction enrichment agent.
/// </summary>
/// <param name="DisplayName">The suggested mention display name.</param>
/// <param name="Evidence">The short evidence string that explains the suggestion.</param>
public sealed record SuggestedInteractionMention(string DisplayName, string? Evidence);
