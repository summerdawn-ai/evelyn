using System.Runtime.CompilerServices;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Agents.Middleware;

/// <summary>
/// Converts recognized terminal provider stream errors into execution failures.
/// </summary>
/// <remarks>
/// Error content can describe non-fatal problems, so only recognized terminal codes throw.
/// Register both delegates to preserve non-streaming execution and its existing HTTP exceptions.
/// </remarks>
internal static class ClientStreamingErrorMiddleware
{
    private static readonly HashSet<string> TerminalErrorCodes = new(StringComparer.Ordinal)
    {
        "rate_limit_exceeded",
        "server_error",
    };

    /// <summary>
    /// Forwards non-streaming invocations without changing their responses or exceptions.
    /// </summary>
    internal static Task<AgentResponse> RunAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, AIAgent innerAgent, CancellationToken cancellationToken) =>
        innerAgent.RunAsync(messages, session, options, cancellationToken);

    /// <summary>
    /// Throws for recognized terminal errors before a protocol adapter can omit them from a stream.
    /// </summary>
    internal static async IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, AIAgent innerAgent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        await foreach (var update in innerAgent.RunStreamingAsync(messages, session, options, cancellationToken).WithCancellation(cancellationToken))
        {
            foreach (var content in update.Contents)
            {
                if (content is ErrorContent { ErrorCode: { } errorCode } error && TerminalErrorCodes.Contains(errorCode))
                {
                    throw new ClientStreamingException(errorCode, error.Message);
                }
            }

            yield return update;
        }
    }
}
