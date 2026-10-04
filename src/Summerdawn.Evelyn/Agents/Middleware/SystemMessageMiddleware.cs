using System.Runtime.CompilerServices;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Agents.Middleware;

/// <summary>
/// Adds configured dynamic system messages before every agent invocation.
/// </summary>
/// <remarks>
/// Dynamic messages are refreshed for every run, including continued conversations, so policy
/// revocations and federation-peer changes take effect without restarting the API.
///
/// Register both the non-streaming and streaming delegates when adding this middleware.
/// Registering only the streaming delegate causes the framework to route non-streaming agent calls
/// through streaming execution, including enrichment calls that require a completed structured response.
/// </remarks>
internal sealed class SystemMessageMiddleware(IReadOnlyList<Func<CancellationToken, Task<ChatMessage>>> systemMessageBuilders)
{
    /// <summary>
    /// Prepends current system messages without changing a non-streaming invocation into a streaming request.
    /// </summary>
    internal async Task<AgentResponse> RunAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, AIAgent innerAgent, CancellationToken cancellationToken)
    {
        var systemMessages = await Task.WhenAll(systemMessageBuilders.Select(builder => builder(cancellationToken)));
        return await innerAgent.RunAsync(systemMessages.Concat(messages), session, options, cancellationToken);
    }

    /// <summary>
    /// Prepends the current dynamic system messages before forwarding the run to the inner agent.
    /// </summary>
    internal async IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, AIAgent innerAgent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var systemMessages = await Task.WhenAll(systemMessageBuilders.Select(builder => builder(cancellationToken)));
        var messagesWithSystemMessages = systemMessages.Concat(messages);

        await foreach (var update in innerAgent.RunStreamingAsync(messagesWithSystemMessages, session, options, cancellationToken).WithCancellation(cancellationToken))
        {
            yield return update;
        }
    }
}
