using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Api;

internal sealed record AssistantResponse(string Answer, string? ConversationId, UsageDetails? Usage);
