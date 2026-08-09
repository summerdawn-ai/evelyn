using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Represents the JSON payload sent for one server-sent query event.
/// </summary>
internal sealed record QueryStreamEventResponse(
    QueryStreamEventType Type,
    Guid QueryId,
    QueryStreamPhase? Phase,
    string? Label,
    string? Answer,
    string? ConversationId,
    UsageDetails? Usage,
    string? Code,
    string? Message);
