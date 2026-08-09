using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Api;

internal sealed record QueryResponse(string Answer, string? ConversationId, UsageDetails? Usage);
