using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Summerdawn.Evelyn.Dashboard.Services;

/// <summary>
/// Sends dashboard queries to the Evelyn API.
/// </summary>
public sealed class EvelynApiClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web)
    {
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
    };

    /// <summary>
    /// Sets the API key sent with every request as the <c>X-Api-Key</c> header.
    /// Pass <see langword="null"/> or an empty string to clear it.
    /// </summary>
    public void SetApiKey(string? key)
    {
        httpClient.DefaultRequestHeaders.Remove("X-Api-Key");
        if (!string.IsNullOrWhiteSpace(key))
        {
            httpClient.DefaultRequestHeaders.Add("X-Api-Key", key);
        }
    }

    /// <summary>
    /// Calls the API health-check endpoint and returns <see langword="true"/> if the request is authorized.
    /// </summary>
    public async Task<bool> CheckAsync(CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.GetAsync("check", cancellationToken);
        return response.IsSuccessStatusCode;
    }

    /// <summary>
    /// Sends a natural-language question to the API and returns the agent response.
    /// </summary>
    public async Task<QueryResponse> AskAsync(string question, string? conversationId = null, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/query", new QueryRequest(question, conversationId), cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(string.IsNullOrWhiteSpace(error)
                    ? $"The API returned {(int)response.StatusCode} ({response.ReasonPhrase})."
                    : error.Trim(),
                inner: null,
                response.StatusCode);
        }

        var payload = await response.Content.ReadFromJsonAsync<QueryResponse>(cancellationToken);
        return payload
            ?? throw new InvalidOperationException("The API response did not contain a query result.");
    }

    /// <summary>
    /// Sends a natural-language question to the AG-UI agent and reports protocol events as they arrive.
    /// </summary>
    public async Task<QueryResponse> AskAgentStreamingAsync(string question, string? conversationId = null,
        Func<AgentStreamEvent, Task>? eventHandler = null, CancellationToken cancellationToken = default)
    {
        var requestPayload = new AgentRequest(
            conversationId,
            Guid.NewGuid().ToString(),
            [new AgentUserMessage(Guid.NewGuid().ToString(), question)]);

        // Response headers are returned as soon as the AG-UI SSE connection is established; the
        // body is intentionally consumed incrementally below.
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/agent")
        {
            Content = JsonContent.Create(requestPayload, options: JsonOptions),
        };
        request.Headers.Accept.ParseAdd("text/event-stream");
        using var response = await httpClient.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        // HTTP failures occur before the SSE protocol starts, so preserve the status and response body.
        if (!response.IsSuccessStatusCode)
        {
            string error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(string.IsNullOrWhiteSpace(error)
                    ? $"The API returned {(int)response.StatusCode} ({response.ReasonPhrase})."
                    : error.Trim(),
                inner: null,
                response.StatusCode);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var reader = new StreamReader(stream);
        var data = new StringBuilder();
        var answer = new StringBuilder();
        string? responseThreadId = conversationId;
        bool runFinished = false;

        // Process one complete SSE data field after the blank-line event delimiter is observed.
        async Task ProcessEventAsync()
        {
            if (data.Length == 0)
            {
                return;
            }

            var payload = JsonSerializer.Deserialize<AgentStreamEvent>(data.ToString(), JsonOptions)
                ?? throw new InvalidOperationException("The AG-UI stream returned an empty event.");
            data.Clear();

            if (!string.IsNullOrWhiteSpace(payload.ThreadId))
            {
                responseThreadId = payload.ThreadId;
            }

            if (payload.Type == "TEXT_MESSAGE_CONTENT" && payload.Delta is not null)
            {
                answer.Append(payload.Delta);
            }

            if (eventHandler is not null)
            {
                await eventHandler(payload);
            }

            switch (payload.Type)
            {
                case "RUN_FINISHED":
                    runFinished = true;
                    break;
                case "RUN_ERROR":
                    if (payload.Code == "conversation_expired")
                    {
                        throw new HttpRequestException(
                            payload.Message ?? "The AG-UI stream returned an expired conversation.",
                            inner: null,
                            HttpStatusCode.NotFound);
                    }

                    throw new InvalidOperationException(payload.Message ?? "The AG-UI stream returned an error.");
            }
        }

        // SSE is line-oriented: comments are ignored, data lines are accumulated, and an empty
        // line marks the end of one event.
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length == 0)
            {
                await ProcessEventAsync();
                if (runFinished)
                {
                    // RUN_FINISHED is terminal for this client. Closing the browser fetch here
                    // may be reported as net::ERR_ABORTED even though the run completed normally.
                    break;
                }

                continue;
            }

            if (line.StartsWith(":", StringComparison.Ordinal))
            {
                // SSE comments are commonly used as keep-alives and do not carry application data.
                continue;
            }

            if (line.StartsWith("data:", StringComparison.Ordinal))
            {
                // Supporting multiple data lines follows the SSE specification before JSON parsing.
                if (data.Length > 0)
                {
                    data.Append('\n');
                }

                data.Append(line.AsSpan(5).TrimStart());
            }
        }

        if (!runFinished && data.Length > 0)
        {
            // Process a final event even if the server closes without an additional blank line.
            await ProcessEventAsync();
        }

        return runFinished
            ? new QueryResponse(answer.ToString(), responseThreadId)
            : throw new InvalidOperationException("The AG-UI stream closed before the run finished.");
    }

    /// <summary>
    /// Represents the dashboard-facing query response payload.
    /// </summary>
    /// <param name="Answer">The agent's answer text.</param>
    /// <param name="ConversationId">The provider-managed conversation identifier, when available.</param>
    public sealed record QueryResponse(string Answer, string? ConversationId);

    /// <summary>
    /// Represents one safe AG-UI event received while a query is running.
    /// </summary>
    public sealed record AgentStreamEvent(
        string Type,
        string? ThreadId,
        string? RunId,
        string? MessageId,
        string? Delta,
        string? ToolCallId,
        string? ToolCallName,
        string? Content,
        string? Code,
        string? Message);

    private sealed record QueryRequest(string Question, string? ConversationId);

    private sealed record AgentRequest(string? ThreadId, string RunId, IReadOnlyList<AgentUserMessage> Messages);

    private sealed record AgentUserMessage(string Id, string Content)
    {
        public string Role => "user";
    }
}
