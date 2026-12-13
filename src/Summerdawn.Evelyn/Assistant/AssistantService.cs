using Microsoft.Agents.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Assistant;

/// <summary>
/// Provides scoped conversational access to Evelyn's assistant agent.
/// Uses provider-managed conversation IDs to continue a prior turn when supported.
/// </summary>
public sealed class AssistantService(IAIAgentFactory factory, ChatClientFactory chatClientFactory, IServiceProvider services) : IDisposable
{
    // Agent creation is deferred until AskAsync is first called. Factory construction resolves provider
    // config and builds the underlying chat client, which may involve network-bound auth setup; paying
    // that cost at injection time would be wasteful if the service is resolved but never queried.
    private readonly Lazy<Task<AIAgent>> agentLazy = new(() => factory.CreateAsync(AgentKeys.Assistant, services));
    private readonly Lazy<Task<AIAgent>> readOnlyAgent = new(() => factory.CreateAsync(AgentKeys.ReadOnlyAssistant, services));
    private bool disposed;

    /// <summary>
    /// Sends a natural-language question to the assistant agent and returns its response.
    /// Resumes a provider-managed conversation when <paramref name="conversationId"/> is provided.
    /// </summary>
    /// <param name="question">The natural-language question.</param>
    /// <param name="conversationId">An optional provider-managed conversation identifier to resume.
    /// If <see langword="null"/>, Foundry Project providers create a hosted conversation and other providers create a fresh session.</param>
    /// <param name="cancellationToken">Cancels the agent request.</param>
    public Task<AssistantResult> AskAsync(string question, string? conversationId = null, CancellationToken cancellationToken = default) =>
        RunAsync(agentLazy, question, conversationId, cancellationToken);

    /// <summary>
    /// Answers a question with only read-only database access, regardless of the conversation history.
    /// </summary>
    public Task<AssistantResult> AskReadOnlyAsync(string question, string? conversationId, CancellationToken cancellationToken) =>
        RunAsync(readOnlyAgent, question, conversationId, cancellationToken);

    private async Task<AssistantResult> RunAsync(Lazy<Task<AIAgent>> selected, string question, string? conversationId, CancellationToken cancellationToken)
    {
        var agent = await selected.Value;
        // The assistant agent relies on provider-managed server-side conversation state so it can continue
        // a prior turn without the caller tracking message history. That capability lives on
        // ChatClientAgent.CreateSessionAsync(conversationId); a plain AIAgent does not have it.
        var chatClientAgent = agent.GetService<ChatClientAgent>()
            ?? throw new InvalidOperationException("The assistant agent must be created by a chat-client provider.");

        var assistantSession = await CreateSessionAsync(chatClientAgent, conversationId, cancellationToken);
        var response = await agent.RunAsync(question, assistantSession.Session, options: null, cancellationToken);
        return new AssistantResult(response.Text ?? string.Empty, assistantSession.GetConversationId(), response.Usage);
    }

    private async Task<AssistantSession> CreateSessionAsync(ChatClientAgent chatClientAgent, string? conversationId, CancellationToken cancellationToken)
    {
        conversationId ??= await chatClientFactory.TryCreateConversationIdAsync(AgentType.Interactive, cancellationToken);
        var session = !string.IsNullOrWhiteSpace(conversationId)
            ? await chatClientAgent.CreateSessionAsync(conversationId, cancellationToken)
            : await chatClientAgent.CreateSessionAsync(cancellationToken);

        string? providerConversationId = conversationId?.StartsWith("conv_", StringComparison.Ordinal) is true
            ? conversationId
            : null;
        return new AssistantSession(session, providerConversationId);
    }

    private sealed record AssistantSession(AgentSession Session, string? ProviderConversationId)
    {
        public string? GetConversationId() => ProviderConversationId ?? AssistantService.GetConversationId(Session);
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
        DisposeCreated(agentLazy);
        DisposeCreated(readOnlyAgent);
    }

    private static void DisposeCreated(Lazy<Task<AIAgent>> agentLazy)
    {
        // Check IsValueCreated before touching agentLazy.Value to avoid triggering agent construction
        // in Dispose, and check IsCompletedSuccessfully to avoid synchronously unwrapping a faulted task.
        if (agentLazy.IsValueCreated && agentLazy.Value.IsCompletedSuccessfully)
        {
            object agent = agentLazy.Value.Result;
            (agent as IDisposable)?.Dispose();
        }
    }
}
