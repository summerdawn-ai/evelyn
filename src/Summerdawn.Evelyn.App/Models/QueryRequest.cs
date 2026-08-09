namespace Summerdawn.Evelyn.App.Models;

/// <summary>
/// Represents a natural-language query request sent to the Evelyn API.
/// </summary>
/// <param name="Question">The question text entered by the user.</param>
/// <param name="ConversationId">The provider-managed conversation identifier, when continuing an existing thread.</param>
public sealed record QueryRequest(string Question, string? ConversationId);
