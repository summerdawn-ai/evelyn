using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Represents the output of one query-agent turn.
/// </summary>
/// <param name="Answer">The agent's answer text.</param>
/// <param name="ConversationId">The provider-managed conversation identifier, when the underlying provider exposes one.</param>
/// <param name="Usage">The token and resource usage reported for the agent turn, when available.</param>
public sealed record QueryResult(string Answer, string? ConversationId, UsageDetails? Usage);
