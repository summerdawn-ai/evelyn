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
/// </remarks>
internal sealed class SystemMessageMiddleware(IReadOnlyList<Func<CancellationToken, Task<ChatMessage>>> systemMessageBuilders)
{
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
