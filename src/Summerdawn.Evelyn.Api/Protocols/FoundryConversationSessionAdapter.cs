using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Adapts hosted agent sessions to Foundry-backed conversations without retaining conversation history in the API.
/// </summary>
/// <remarks>
/// Foundry conversations are the sole history authority. The AG-UI client supplies the Foundry
/// <c>conv_*</c> ID as its thread ID, and A2A clients supply the same ID as their context ID, when
/// resuming a provider-managed conversation. Any other hosted session ID is rejected rather than
/// creating an unbound session.
/// </remarks>
internal sealed class FoundryConversationSessionAdapter : AgentSessionStore
{
    /// <inheritdoc/>
    public override ValueTask DeleteSessionAsync(AIAgent agent, string sessionStoreId, CancellationToken cancellationToken = default) =>
        ValueTask.CompletedTask;

    /// <inheritdoc/>
    public override async ValueTask<AgentSession> GetSessionAsync(AIAgent agent, string sessionStoreId,
        CancellationToken cancellationToken = default)
    {
        var chatClientAgent = agent.GetService<ChatClientAgent>()
            ?? throw new InvalidOperationException("The hosted assistant agent must be created by a chat-client provider.");

        // Foundry validates the supplied provider ID when it runs the session. Do not silently
        // replace an unrecognized hosted-protocol ID with an unbound session.
        if (sessionStoreId.StartsWith("conv_", StringComparison.Ordinal) || sessionStoreId.StartsWith("resp_", StringComparison.Ordinal))
        {
            return await chatClientAgent.CreateSessionAsync(sessionStoreId, cancellationToken);
        }

        throw new BadHttpRequestException("A hosted agent session ID must be a Foundry conversation or response ID.");
    }

    /// <inheritdoc/>
    public override ValueTask SaveSessionAsync(AIAgent agent, string sessionStoreId, AgentSession session,
        CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}
