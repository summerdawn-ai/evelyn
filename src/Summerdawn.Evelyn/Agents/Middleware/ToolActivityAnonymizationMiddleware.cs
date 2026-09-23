using System.Runtime.CompilerServices;

using Microsoft.Agents.AI;
using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Agents.Tools;

namespace Summerdawn.Evelyn.Agents.Middleware;

/// <summary>
/// Applies tool-specific anonymizers to agent updates before they reach client-facing protocols.
/// </summary>
internal static class ToolActivityAnonymizationMiddleware
{
    private static readonly IReadOnlyDictionary<string, Func<AIContent, AIContent>> Anonymizers =
        new Dictionary<string, Func<AIContent, AIContent>>(StringComparer.OrdinalIgnoreCase)
        {
            ["query_database"] = QueryDatabaseToolHandler.Anonymize,
            ["query_database_pipeline"] = QueryDatabaseToolHandler.Anonymize,
            ["query_database_federation"] = QueryDatabaseToolHandler.Anonymize,
        };

    /// <summary>
    /// Anonymizes registered tool calls and their corresponding results while preserving all other content.
    /// </summary>
    internal static async IAsyncEnumerable<AgentResponseUpdate> RunStreamingAsync(IEnumerable<ChatMessage> messages, AgentSession? session,
        AgentRunOptions? options, AIAgent innerAgent, [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        var callAnonymizers = new Dictionary<string, Func<AIContent, AIContent>>(StringComparer.Ordinal);

        await foreach (var update in innerAgent.RunStreamingAsync(messages, session, options, cancellationToken).WithCancellation(cancellationToken))
        {
            bool anonymized = false;
            var contents = new List<AIContent>(update.Contents.Count);

            foreach (var content in update.Contents)
            {
                if (content is FunctionCallContent functionCall
                    && Anonymizers.TryGetValue(functionCall.Name, out var anonymizer))
                {
                    callAnonymizers[functionCall.CallId] = anonymizer;
                    contents.Add(anonymizer(functionCall));
                    anonymized = true;
                }
                else if (content is FunctionResultContent functionResult
                    && callAnonymizers.Remove(functionResult.CallId, out anonymizer))
                {
                    contents.Add(anonymizer(functionResult));
                    anonymized = true;
                }
                else
                {
                    contents.Add(content);
                }
            }

            yield return anonymized ? CreateAnonymizedUpdate(update, contents) : update;
        }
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
