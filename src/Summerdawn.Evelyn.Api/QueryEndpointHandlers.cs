using System.Net.ServerSentEvents;
using System.Runtime.CompilerServices;
using System.Text.Json;
using System.Text.Json.Serialization;

using Summerdawn.Evelyn.Orchestration;

namespace Summerdawn.Evelyn.Api;

/// <summary>
/// Handles HTTP requests for the API query endpoints.
/// </summary>
/// <remarks>
/// This type owns HTTP transport concerns for query requests. Query execution remains in
/// <see cref="QueryService"/>, so the application entry point only composes the host and maps
/// this endpoint group. The type is intentionally non-static so it can also serve as the
/// category for the typed <see cref="ILogger{TCategoryName}"/> used by the streaming handler.
/// </remarks>
internal sealed class QueryEndpointHandlers
{
    // Keep the SSE contract serializer configured once and shared across requests; its options never vary
    // per query, and sharing avoids allocating a serializer configuration for every streamed request.
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() },
    };

    /// <summary>
    /// Handles a complete, non-streaming query request.
    /// </summary>
    internal static async Task<IResult> HandleQueryAsync(QueryRequest request, QueryService queryService, CancellationToken cancellationToken)
    {
        // Reject invalid input before resolving agent state or starting any provider work.
        if (string.IsNullOrWhiteSpace(request.Question))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["question"] = ["Question is required."],
            });
        }

        var result = await queryService.AskAsync(request.Question, request.ConversationId, cancellationToken);
        return Results.Ok(new QueryResponse(result.Answer, result.ConversationId, result.Usage));
    }

    /// <summary>
    /// Starts a server-sent event response for a streaming query.
    /// </summary>
    /// <remarks>
    /// The response is configured to avoid intermediary caching and buffering so progress events
    /// reach the caller as soon as they are produced.
    /// </remarks>
    internal static IResult HandleQueryStream(QueryRequest request, QueryService queryService, ILogger<QueryEndpointHandlers> logger,
        HttpContext context, CancellationToken cancellationToken)
    {
        // Keep validation identical to the regular endpoint so both transports have the same contract.
        if (string.IsNullOrWhiteSpace(request.Question))
        {
            return Results.ValidationProblem(new Dictionary<string, string[]>
            {
                ["question"] = ["Question is required."],
            });
        }

        // Intermediaries must forward progress events immediately instead of caching or buffering them.
        context.Response.Headers.CacheControl = "no-cache";
        context.Response.Headers["X-Accel-Buffering"] = "no";

        return TypedResults.ServerSentEvents(
            StreamQueryAsync(request, queryService, logger, cancellationToken));
    }

    /// <summary>
    /// Converts query progress and result events into serialized SSE items.
    /// </summary>
    /// <remarks>
    /// The enumerator is advanced explicitly so failures can be converted into a safe error event
    /// outside the exception handler; C# does not permit yielding from a <c>catch</c> block.
    /// </remarks>
    private static async IAsyncEnumerable<SseItem<string>> StreamQueryAsync(QueryRequest request, QueryService queryService, ILogger logger,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        // One ID correlates the queued event, every orchestration update, and the final answer.
        var queryId = Guid.NewGuid();

        // Send an event before agent creation so slow provider setup is visible to the caller.
        yield return CreateSseItem(new QueryStreamEventResponse(
            Type: QueryStreamEventType.Progress,
            QueryId: queryId,
            Phase: QueryStreamPhase.Queued,
            Label: "Received your question",
            Answer: null,
            ConversationId: null,
            Usage: null,
            Code: null,
            Message: null), JsonOptions);

        await using var updates = queryService.AskStreamingAsync(request.Question, queryId, request.ConversationId, cancellationToken)
            .GetAsyncEnumerator(cancellationToken);

        // Advance the core stream one item at a time so transport failures can be surfaced as SSE.
        while (true)
        {
            QueryStreamEvent? update = null;
            Exception? failure = null;
            bool hasUpdate = false;

            try
            {
                hasUpdate = await updates.MoveNextAsync();
                if (hasUpdate)
                {
                    update = updates.Current;
                }
            }
            catch (Exception exception)
            {
                failure = exception;
            }

            if (failure is not null)
            {
                // Client cancellation is a normal disconnect; other failures become a safe protocol event.
                if (failure is OperationCanceledException && cancellationToken.IsCancellationRequested)
                {
                    yield break;
                }

                logger.LogError(failure, "Streaming query {QueryId} failed.", queryId);
                yield return CreateSseItem(new QueryStreamEventResponse(
                    Type: QueryStreamEventType.Error,
                    QueryId: queryId,
                    Phase: QueryStreamPhase.Failed,
                    Label: null,
                    Answer: null,
                    ConversationId: null,
                    Usage: null,
                    Code: IsExpiredConversationError(failure, request.ConversationId) ? "conversation_expired" : null,
                    Message: "Something went wrong while processing your question."), JsonOptions);
                yield break;
            }

            if (!hasUpdate)
            {
                // A completed core stream without another event should close the SSE response cleanly.
                yield break;
            }

            yield return CreateSseItem(ToResponse(update!), JsonOptions);
        }
    }

    /// <summary>
    /// Projects an internal orchestration event onto the public, safe SSE response shape.
    /// </summary>
    private static QueryStreamEventResponse ToResponse(QueryStreamEvent update) =>
        update.Type switch
        {
            QueryStreamEventType.Progress => new(
                Type: QueryStreamEventType.Progress,
                update.QueryId,
                update.Phase,
                update.Label,
                Answer: null,
                ConversationId: null,
                Usage: null,
                Code: null,
                Message: null),
            QueryStreamEventType.Answer => new(
                Type: QueryStreamEventType.Answer,
                update.QueryId,
                update.Phase,
                update.Label,
                update.Result?.Answer,
                update.Result?.ConversationId,
                update.Result?.Usage,
                Code: null,
                Message: null),
            _ => throw new InvalidOperationException($"Unsupported query stream event type '{update.Type}'."),
        };

    /// <summary>
    /// Determines whether a provider failure specifically identifies the requested conversation as expired.
    /// </summary>
    /// <param name="exception">The provider failure to classify.</param>
    /// <param name="conversationId">The conversation identifier supplied with the request.</param>
    private static bool IsExpiredConversationError(Exception exception, string? conversationId)
    {
        // Never turn an unrelated request failure into a retry when this request started a new conversation.
        if (string.IsNullOrWhiteSpace(conversationId) || exception is not HttpRequestException httpException)
        {
            return false;
        }

        string message = httpException.Message;
        if (!message.Contains(conversationId, StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (httpException.StatusCode is System.Net.HttpStatusCode.NotFound)
        {
            return true;
        }

        return httpException.StatusCode is System.Net.HttpStatusCode.InternalServerError
            && (message.Contains("previous_response_id", StringComparison.OrdinalIgnoreCase)
                || message.Contains("invalid_request_error", StringComparison.OrdinalIgnoreCase)
                || message.Contains("invalid_value", StringComparison.OrdinalIgnoreCase)
                || message.Contains("begins with 'resp'", StringComparison.OrdinalIgnoreCase)
                || message.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
                || message.Contains("doesn't exist", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Serializes one response payload using the stable SSE event name consumed by clients.
    /// </summary>
    private static SseItem<string> CreateSseItem(QueryStreamEventResponse response, JsonSerializerOptions jsonOptions) =>
        new(JsonSerializer.Serialize(response, jsonOptions), eventType: "query");
}
