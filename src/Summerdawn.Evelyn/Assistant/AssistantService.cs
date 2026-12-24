using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Assistant;

// Agent Framework's session-store contract remains experimental.
#pragma warning disable MAAI001

/// <summary>
/// Provides scoped conversational access to Evelyn's assistant agent.
/// </summary>
public sealed class AssistantService(IAIAgentFactory factory, AgentSessionStore sessions, IServiceProvider services) : IDisposable
{
    // Agent creation is deferred until AskAsync is first called. Factory construction resolves provider
    // config and builds the underlying chat client, which may involve network-bound auth setup; paying
    // that cost at injection time would be wasteful if the service is resolved but never queried.
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.Assistant, services));
    private bool disposed;

    /// <summary>
    /// Sends a natural-language question to the assistant agent and returns its response.
    /// Resumes a local conversation when <paramref name="conversationId"/> is provided.
    /// </summary>
    /// <param name="question">The natural-language question.</param>
    /// <param name="conversationId">The local conversation to resume, or null to start a new one.</param>
    /// <param name="cancellationToken">Cancels the agent request.</param>
    public async Task<AssistantResult> AskAsync(string question, string? conversationId = null, CancellationToken cancellationToken = default)
    {
        var agent = await agentLazy.Value;

        // CLI and MCP calls use the same owner partition as the hosted assistant, so a chat can move between clients.
        string id = string.IsNullOrWhiteSpace(conversationId) ? Guid.NewGuid().ToString() : conversationId;
        var key = new AgentSessionStoreKey(id).WithPartition("isolation", "owner");
        var session = await sessions.GetOrCreateSessionAsync(agent, key, cancellationToken);

        // Run inference and tools in memory. Persist the completed turn before returning its conversation ID.
        var response = await agent.RunAsync(question, session, options: null, cancellationToken);
        await sessions.SaveSessionAsync(agent, key, session, cancellationToken);
        return new AssistantResult(response.Text ?? string.Empty, key.SessionId, response.Usage);
    }

    /// <inheritdoc/>
    public void Dispose()
    {
        if (disposed)
        {
            return;
        }
        disposed = true;
        // Check IsValueCreated before touching agentLazy.Value to avoid triggering agent construction
        // in Dispose, and check IsCompletedSuccessfully to avoid synchronously unwrapping a faulted task.
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            object agent = agentLazy.Value.Result;
            (agent as IDisposable)?.Dispose();
        }
    }
}

#pragma warning restore MAAI001
