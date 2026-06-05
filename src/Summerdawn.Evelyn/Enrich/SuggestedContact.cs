namespace Summerdawn.Evelyn.Enrich;

/// <summary>
/// Represents a contact suggestion returned by the interaction enrichment agent.
/// </summary>
/// <param name="Name">
/// The suggested contact name.
/// </param>
/// <param name="Evidence">
/// The short evidence string that explains the suggestion.
/// </param>
public sealed record SuggestedContact(string Name, string? Evidence);
