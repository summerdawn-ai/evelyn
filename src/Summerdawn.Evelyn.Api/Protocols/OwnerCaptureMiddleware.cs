using System.Runtime.CompilerServices;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.Caching.Memory;

using Summerdawn.Evelyn.Assistant;

namespace Summerdawn.Evelyn.Api.Protocols;

/// <summary>
/// Handles one user message at a time on the owner assistant only. The provider, conversation
/// history and client-defined tools cannot supply arguments to the write function.
/// </summary>
internal sealed class OwnerCaptureMiddleware(InteractionCapture capture, IHttpContextAccessor http, IMemoryCache cache)
{
    internal async Task<AgentResponse> RunAsync(IEnumerable<ChatMessage> messages, AgentSession? session, AgentRunOptions? options, AIAgent innerAgent,
        CancellationToken cancellationToken)
    {
        var reply = await TryRunAsync(messages, session, cancellationToken);
        return reply ?? await innerAgent.RunAsync(messages, session, options, cancellationToken);
    }

    internal async IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session, AgentRunOptions? options,
        AIAgent innerAgent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var reply = await TryRunAsync(messages, session, cancellationToken);
        if (reply is not null)
        {
            foreach (var update in reply.ToAgentResponseUpdates())
            {
                yield return update;
            }
            yield break;
        }

        await foreach (var update in innerAgent.RunStreamingAsync(messages, session, options, cancellationToken))
        {
            yield return update;
        }
    }

    private async Task<AgentResponse?> TryRunAsync(IEnumerable<ChatMessage> messages, AgentSession? session, CancellationToken cancellationToken)
    {
        bool dashboard = http.HttpContext?.Request.Path == "/api/agent";
        string? id = (session as ChatClientAgentSession)?.ConversationId;
        string host = dashboard ? "dashboard" : "a2a";
        var input = messages.ToArray();
        if (input is not [{ Role: var role, Contents: [TextContent text] }] || role != ChatRole.User)
        {
            bool pending = cache.TryGetValue((host, id), out _);
            cache.Remove((host, id));
            if (pending || input.SelectMany(m => m.Contents).OfType<TextContent>().Any(t => InteractionCapture.IsReport(t.Text)))
            {
                return new AgentResponse(new ChatMessage(ChatRole.Assistant, "I need a single plain-text report from the owner. Nothing was saved."));
            }
            return null;
        }

        var reply = await HandleAsync(host, id, text.Text, cancellationToken);
        if (reply is null)
        {
            return null;
        }

        List<ChatMessage> output = [];
        if (dashboard && reply.Call is not null && reply.Result is not null)
        {
            output.Add(new(ChatRole.Assistant, [reply.Call]) { MessageId = Guid.NewGuid().ToString("N") });
            output.Add(new(ChatRole.Tool, [reply.Result]) { MessageId = Guid.NewGuid().ToString("N") });
        }
        output.Add(new(ChatRole.Assistant, reply.Answer) { MessageId = Guid.NewGuid().ToString("N") });
        return new AgentResponse(output) { ResponseId = Guid.NewGuid().ToString("N") };
    }

    /// <summary>
    /// Keeps an expiring candidate list in memory, isolated by protocol. Conversation IDs
    /// identify pending clarification only and never grant permission to record anything.
    /// </summary>
    internal async Task<InteractionCapture.Reply?> HandleAsync(string host, string? id, string message, CancellationToken cancellationToken)
    {
        var key = (host, id);
        // A repeated name-only reply must not become a new write or an unrelated provider question.
        if (cache.Get(key) is string previous && string.Equals(previous, message, StringComparison.Ordinal))
        {
            return new("I already handled that reply. I didn't add another lunch.");
        }
        var pending = cache.Get(key) as InteractionCapture.Pending;
        cache.Remove(key);
        var reply = await capture.TryRunAsync(message, pending, cancellationToken);
        if (reply?.Clarification is not null && !string.IsNullOrWhiteSpace(id))
        {
            cache.Set(key, reply.Clarification, TimeSpan.FromMinutes(10));
        }
        else if (pending is not null && reply?.Result is not null)
        {
            cache.Set(key, message, TimeSpan.FromMinutes(10));
        }
        return reply;
    }
}
