using System.ClientModel;

using Microsoft.Agents.AI;

namespace Summerdawn.Evelyn.Api;

// Agent Framework's session-store contract remains experimental.
#pragma warning disable MAAI001

/// <summary>
/// Adapts hosted agent sessions to Foundry-backed conversations without retaining conversation history in the API.
/// </summary>
/// <remarks>
/// Foundry conversations are the sole history authority. The AG-UI client supplies the Foundry
/// <c>conv_*</c> ID as its thread ID, and A2A clients supply the same ID as their context ID, when
/// resuming a provider-managed conversation. Any other hosted session ID is rejected with Foundry's
/// <c>conversation_not_found</c> error rather than creating an unbound session.
/// </remarks>
internal sealed class FoundryConversationSessionAdapter : AgentSessionStore
{
    /// <inheritdoc/>
    public override async ValueTask<AgentSession?> GetSessionAsync(AIAgent agent, AgentSessionStoreKey key,
        CancellationToken cancellationToken = default)
    {
        string sessionStoreId = key.SessionId;
        var chatClientAgent = agent.GetService<ChatClientAgent>()
            ?? throw new InvalidOperationException("The hosted assistant agent must be created by a chat-client provider.");

        // Foundry validates conversation IDs when it runs the session. Reject any other hosted-protocol ID
        // with the same error Foundry would return, rather than creating an unbound session.
        if (!sessionStoreId.StartsWith("conv_", StringComparison.Ordinal) && !sessionStoreId.StartsWith("resp_", StringComparison.Ordinal))
        {
            throw new ClientResultException($"HTTP 400 (invalid_request_error: conversation_not_found) Conversation with id '{sessionStoreId}' not found.");
        }

        return await chatClientAgent.CreateSessionAsync(sessionStoreId, cancellationToken);
    }

    /// <inheritdoc/>
    public override ValueTask SaveSessionAsync(AIAgent agent, AgentSessionStoreKey key, AgentSession session,
        CancellationToken cancellationToken = default) => ValueTask.CompletedTask;

    /// <inheritdoc/>
    public override ValueTask DeleteSessionAsync(AIAgent agent, AgentSessionStoreKey key,
        CancellationToken cancellationToken = default) => ValueTask.CompletedTask;
}

#pragma warning restore MAAI001
