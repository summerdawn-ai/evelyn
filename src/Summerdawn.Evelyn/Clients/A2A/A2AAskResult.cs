namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Represents the answer returned by a remote A2A endpoint.
/// </summary>
/// <param name="Answer">The answer text returned by the remote agent.</param>
/// <param name="ConversationId">The conversation identifier returned by the remote endpoint, if available.</param>
public sealed record A2AAskResult(string Answer, string? ConversationId);
