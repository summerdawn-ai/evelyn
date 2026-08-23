using Microsoft.Agents.AI;
using Microsoft.Agents.AI.Hosting;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Adapts AG-UI session callbacks to Foundry-backed conversations without retaining agent state in the API.
/// </summary>
/// <remarks>
/// Foundry conversations are the sole history authority. The AG-UI client supplies the Foundry
/// <c>conv_*</c> ID as its thread ID and sends only the incremental input for each subsequent turn.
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
            ?? throw new InvalidOperationException("The hosted query agent must be created by a chat-client provider.");

        // Only a Foundry conversation ID represents the stable AG-UI thread for provider-managed history.
        if (sessionStoreId.StartsWith("conv_", StringComparison.Ordinal))
        {
            return await chatClientAgent.CreateSessionAsync(sessionStoreId, cancellationToken);
        }

        return await chatClientAgent.CreateSessionAsync(cancellationToken);
    }

    /// <inheritdoc/>
    public override ValueTask SaveSessionAsync(AIAgent agent, string sessionStoreId, AgentSession session,
        CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}
