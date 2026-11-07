using System.Runtime.CompilerServices;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Tools;

namespace Summerdawn.Evelyn.Agents.Middleware;

/// <summary>
/// Applies tool-specific anonymizers to agent responses before they reach client-facing protocols.
/// </summary>
/// <remarks>
/// Anonymization replaces client-facing content without mutating the original tool messages,
/// which may also be retained in the session's model-facing history.
///
/// Register both the non-streaming and streaming delegates when adding this middleware.
/// Registering only the streaming delegate causes the framework to route non-streaming agent calls
/// through streaming execution, including enrichment calls that require a completed structured response.
/// </remarks>
internal static class ToolActivityAnonymizationMiddleware
{
    private static readonly IReadOnlyDictionary<string, Func<AIContent, AIContent>> Anonymizers =
        new Dictionary<string, Func<AIContent, AIContent>>(StringComparer.OrdinalIgnoreCase)
        {
            // Built-in tools.
            ["query_database"] = QueryDatabaseToolHandler.Anonymize,
            ["query_database_deduplication"] = QueryDatabaseToolHandler.Anonymize,
            ["query_database_attribution"] = QueryDatabaseToolHandler.Anonymize,
            ["query_database_federation"] = QueryDatabaseToolHandler.Anonymize,
            // Provider tools.
            ["web_search"] = WebSearchToolAnonymizer.Anonymize
        };

    /// <summary>
    /// Anonymizes a completed response without changing its invocation into a streaming request.
    /// </summary>
    internal static async Task<AgentResponse> RunAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, AIAgent innerAgent, CancellationToken cancellationToken)
    {
        var response = await innerAgent.RunAsync(messages, session, options, cancellationToken);
        var callAnonymizers = new Dictionary<string, Func<AIContent, AIContent>>(StringComparer.Ordinal);
        var messagesToReturn = new List<ChatMessage>(response.Messages.Count);
        foreach (var message in response.Messages)
        {
            if (AnonymizeContents(message.Contents, callAnonymizers) is { } contents)
            {
                // Response messages may also be retained in the session's model-facing history.
                var anonymizedMessage = message.Clone();
                anonymizedMessage.Contents = contents;
                messagesToReturn.Add(anonymizedMessage);
            }
            else
            {
                messagesToReturn.Add(message);
            }
        }

        response.Messages = messagesToReturn;
        return response;
    }

    /// <summary>
    /// Anonymizes registered tool calls and their corresponding results while preserving all other content.
    /// </summary>
    internal static async IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, AIAgent innerAgent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var callAnonymizers = new Dictionary<string, Func<AIContent, AIContent>>(StringComparer.Ordinal);

        await foreach (var update in innerAgent.RunStreamingAsync(messages, session, options, cancellationToken).WithCancellation(cancellationToken))
        {
            yield return AnonymizeContents(update.Contents, callAnonymizers) is { } contents ? CreateAnonymizedUpdate(update, contents) : update;
        }
    }

    private static IList<AIContent>? AnonymizeContents(IList<AIContent> original, Dictionary<string, Func<AIContent, AIContent>> callAnonymizers)
    {
        bool anonymized = false;
        var contents = new List<AIContent>(original.Count);
        foreach (var content in original)
        {
            if (content is FunctionCallContent functionCall && Anonymizers.TryGetValue(functionCall.Name, out var anonymizer))
            {
                callAnonymizers[functionCall.CallId] = anonymizer;
                contents.Add(anonymizer(functionCall));
                anonymized = true;
            }
            else if (content is FunctionResultContent functionResult && callAnonymizers.Remove(functionResult.CallId, out anonymizer))
            {
                contents.Add(anonymizer(functionResult));
                anonymized = true;
            }
            else if (content is WebSearchToolCallContent or WebSearchToolResultContent
                && Anonymizers.TryGetValue("web_search", out var webSearchAnonymizer))
            {
                contents.Add(webSearchAnonymizer(content));
                anonymized = true;
            }
            else
            {
                contents.Add(content);
            }
        }

        return anonymized ? contents : null;
    }

    private static AgentResponseUpdate CreateAnonymizedUpdate(AgentResponseUpdate update, IList<AIContent> contents) =>
        new()
        {
            AgentId = update.AgentId,
            AuthorName = update.AuthorName,
            Role = update.Role,
            Contents = contents,
            ResponseId = update.ResponseId,
            MessageId = update.MessageId,
            CreatedAt = update.CreatedAt,
            ContinuationToken = update.ContinuationToken,
            FinishReason = update.FinishReason,
        };
}
