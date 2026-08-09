using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Wraps the query agent for scoped query execution.
/// Uses provider-managed conversation IDs to continue a prior turn when supported.
/// </summary>
public sealed class QueryService(IAIAgentFactory factory, IServiceProvider services, ILogger<QueryService> logger) : IDisposable
{
    // Agent creation is deferred until AskAsync is first called. Factory construction resolves provider
    // config and builds the underlying chat client, which may involve network-bound auth setup; paying
    // that cost at injection time would be wasteful if the service is resolved but never queried.
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.Query, services));
    private bool disposed;

    /// <summary>
    /// Sends a natural-language question to the query agent and returns its response.
    /// Resumes a provider-managed conversation when <paramref name="conversationId"/> is provided.
    /// </summary>
    /// <param name="question">The natural-language question.</param>
    /// <param name="conversationId">An optional provider-managed conversation identifier to resume.
    /// If <see langword="null"/>, a fresh session is created for this turn.</param>
    /// <param name="cancellationToken">Cancels the agent request.</param>
    public async Task<QueryResult> AskAsync(string question, string? conversationId = null, CancellationToken cancellationToken = default)
    {
        logger.LogDebug("Query received: conversation_id={ConversationId}", conversationId ?? "(new)");

        var agent = await agentLazy.Value;
        // The query agent relies on provider-managed server-side conversation state so it can continue
        // a prior turn without the caller tracking message history. That capability lives on
        // ChatClientAgent.CreateSessionAsync(conversationId); a plain AIAgent does not have it.
        var chatClientAgent = agent.GetService<ChatClientAgent>()
            ?? throw new InvalidOperationException("The query agent must be created by a chat-client provider.");

        var session = await CreateSessionAsync(chatClientAgent, conversationId, cancellationToken);
        var response = await agent.RunWithLoggingAsync(question, session, AgentKeys.Query, logger, cancellationToken: cancellationToken);

        logger.LogDebug("Query completed: conversation_id={ConversationId}", GetConversationId(session));
        return new QueryResult(response.Text ?? string.Empty, GetConversationId(session));
    }

    private static async Task<AgentSession> CreateSessionAsync(ChatClientAgent chatClientAgent, string? conversationId, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(conversationId))
        {
            return await chatClientAgent.CreateSessionAsync(conversationId, cancellationToken);
        }

        return await chatClientAgent.CreateSessionAsync(cancellationToken);
    }

    private static string? GetConversationId(AgentSession session) => (session as ChatClientAgentSession)?.ConversationId;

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
