using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Query;

/// <summary>
/// Provides a scoped wrapper around the query agent.
/// Maintains a default conversation session for the lifetime of the scope; additional
/// sessions can be created via <see cref="CreateSessionAsync"/>.
/// </summary>
public sealed class QueryService(IAIAgentFactory factory, IServiceProvider services) : IDisposable
{
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.Query, services));
    private AgentSession? defaultSession;
    private bool disposed;

    /// <summary>
    /// Sends a natural-language question to the query agent and returns its response.
    /// Uses the service's default session unless <paramref name="session"/> is provided.
    /// </summary>
    /// <param name="question">
    /// The natural-language question.
    /// </param>
    /// <param name="session">
    /// An optional session to use. If <see langword="null"/>, the default internal session is used,
    /// preserving conversation history across calls within the same scope.
    /// </param>
    /// <param name="cancellationToken">
    /// A token to cancel the operation.
    /// </param>
    public async Task<string> AskAsync(
        string question, AgentSession? session = null, CancellationToken cancellationToken = default)
    {
        var agent = await agentLazy.Value;
        defaultSession ??= await agent.CreateSessionAsync(cancellationToken);
        var response = await agent.RunAsync(question, session ?? defaultSession, options: null, cancellationToken);
        return response.Text ?? string.Empty;
    }

    /// <summary>
    /// Creates a new isolated conversation session for use with <see cref="AskAsync"/>.
    /// </summary>
    public async Task<AgentSession> CreateSessionAsync(CancellationToken cancellationToken = default)
    {
        var agent = await agentLazy.Value;
        return await agent.CreateSessionAsync(cancellationToken);
    }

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
            (agentLazy.Value.Result as IDisposable)?.Dispose();
        }
    }
}
