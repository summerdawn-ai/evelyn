using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Wraps the query agent for scoped query execution.
/// Uses provider-managed conversation IDs to continue a prior turn when supported.
/// </summary>
public sealed class QueryService(IAIAgentFactory factory, IServiceProvider services) : IDisposable
{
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
        var agent = await agentLazy.Value;
        if (agent is not ChatClientAgent chatClientAgent)
        {
            throw new InvalidOperationException("The query agent must be created by a chat-client provider.");
        }

        var session = await CreateSessionAsync(chatClientAgent, conversationId, cancellationToken);
        var response = await agent.RunAsync(question, session, options: null, cancellationToken);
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
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            object agent = agentLazy.Value.Result;
            (agent as IDisposable)?.Dispose();
        }
    }
}
