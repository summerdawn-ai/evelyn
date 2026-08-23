using System.Runtime.CompilerServices;
using System.Text;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Orchestration;

/// <summary>
/// Wraps the query agent for scoped query execution.
/// Uses provider-managed conversation IDs to continue a prior turn when supported.
/// </summary>
public sealed class QueryService(IAIAgentFactory factory, ChatClientFactory chatClientFactory, IServiceProvider services, ILogger<QueryService> logger) : IDisposable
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
    /// If <see langword="null"/>, Foundry Project providers create a hosted conversation and other providers create a fresh session.</param>
    /// <param name="cancellationToken">Cancels the agent request.</param>
    public async Task<QueryResult> AskAsync(string question, string? conversationId = null, CancellationToken cancellationToken = default)
    {
        var agent = await agentLazy.Value;
        // The query agent relies on provider-managed server-side conversation state so it can continue
        // a prior turn without the caller tracking message history. That capability lives on
        // ChatClientAgent.CreateSessionAsync(conversationId); a plain AIAgent does not have it.
        var chatClientAgent = agent.GetService<ChatClientAgent>()
            ?? throw new InvalidOperationException("The query agent must be created by a chat-client provider.");

        var querySession = await CreateSessionAsync(chatClientAgent, conversationId, cancellationToken);
        var response = await agent.RunAsync(question, querySession.Session, options: null, cancellationToken);
        return new QueryResult(response.Text ?? string.Empty, querySession.GetConversationId(), response.Usage);
    }

    /// <summary>
    /// Sends a natural-language question to the query agent and emits safe progress updates before the final answer.
    /// </summary>
    /// <param name="question">The natural-language question.</param>
    /// <param name="queryId">The identifier to include with every emitted update.</param>
    /// <param name="conversationId">An optional provider-managed conversation identifier to resume.</param>
    /// <param name="cancellationToken">Cancels the agent request.</param>
    public async IAsyncEnumerable<QueryStreamEvent> AskStreamingAsync(string question, Guid queryId, string? conversationId = null,
        [EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        logger.LogInformation("Started streaming query {QueryId}.", queryId);

        // The API can show this immediately while the provider agent and session are being prepared.
        yield return Progress(queryId, QueryStreamPhase.Started, "Thinking about it");

        // Reuse the same provider-managed session behavior as the regular query path.
        var agent = await agentLazy.Value;
        var chatClientAgent = agent.GetService<ChatClientAgent>()
            ?? throw new InvalidOperationException("The query agent must be created by a chat-client provider.");

        var querySession = await CreateSessionAsync(chatClientAgent, conversationId, cancellationToken);

        // Track tool calls by ID so repeated provider updates do not duplicate progress events.
        var answer = new StringBuilder();
        var toolCallIds = new HashSet<string>(StringComparer.Ordinal);
        bool draftStarted = false;
        int toolCallCount = 0;
        UsageDetails? usage = null;

        // The agent stream contains both tool activity and answer text; translate only safe,
        // high-level milestones, retain answer fragments, and keep its final usage payload for the result.
        await foreach (var update in agent.RunStreamingAsync(question, querySession.Session, options: null, cancellationToken)
            .WithCancellation(cancellationToken))
        {
            foreach (var content in update.Contents)
            {
                if (content is UsageContent usageContent)
                {
                    // Providers attach usage as stream content after generating a response, not as an update property.
                    usage = usageContent.Details;
                }
                // The agent middleware has already removed SQL, arguments, and returned rows.
                else if (content is FunctionCallContent { Name: "database_query" } functionCall
                    && toolCallIds.Add(functionCall.CallId))
                {
                    toolCallCount++;
                    yield return Progress(queryId, QueryStreamPhase.ToolStart, "Checking the database");
                }
                else if (content is FunctionResultContent functionResult
                    && toolCallIds.Remove(functionResult.CallId))
                {
                    yield return Progress(queryId, QueryStreamPhase.ToolComplete, "Got database results");
                }
            }

            if (!string.IsNullOrEmpty(update.Text))
            {
                if (!draftStarted)
                {
                    // Emit this once, before the first answer fragment reaches the accumulator.
                    draftStarted = true;
                    yield return Progress(queryId, QueryStreamPhase.DraftStart, "Drafting response");
                }

                // The current contract streams progress labels, so answer fragments are combined
                // server-side and emitted as one final answer event.
                answer.Append(update.Text);
            }
        }
        logger.LogInformation("Completed streaming query {QueryId} with {ToolCallCount} database tool call(s).", queryId, toolCallCount);

        // The final answer transports both accumulated text and the latest usage reported by the provider.
        yield return new QueryStreamEvent(
            queryId,
            QueryStreamEventType.Answer,
            QueryStreamPhase.Completed,
            Label: null,
            Result: new QueryResult(answer.ToString(), querySession.GetConversationId(), usage),
            DateTimeOffset.UtcNow);
    }

    private async Task<QuerySession> CreateSessionAsync(ChatClientAgent chatClientAgent, string? conversationId, CancellationToken cancellationToken)
    {
        conversationId ??= await chatClientFactory.TryCreateConversationIdAsync(AgentKeys.Query, cancellationToken);
        var session = !string.IsNullOrWhiteSpace(conversationId)
            ? await chatClientAgent.CreateSessionAsync(conversationId, cancellationToken)
            : await chatClientAgent.CreateSessionAsync(cancellationToken);

        string? providerConversationId = conversationId?.StartsWith("conv_", StringComparison.Ordinal) is true
            ? conversationId
            : null;
        return new QuerySession(session, providerConversationId);
    }

    private sealed record QuerySession(AgentSession Session, string? ProviderConversationId)
    {
        public string? GetConversationId() => ProviderConversationId ?? QueryService.GetConversationId(Session);
    }

    private static string? GetConversationId(AgentSession session) => (session as ChatClientAgentSession)?.ConversationId;

    private static QueryStreamEvent Progress(Guid queryId, QueryStreamPhase phase, string label) =>
        new(queryId, QueryStreamEventType.Progress, phase, label, Result: null, DateTimeOffset.UtcNow);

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
