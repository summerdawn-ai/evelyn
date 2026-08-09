using System.Net;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;

namespace Summerdawn.Evelyn.Dashboard.Services;

/// <summary>
/// Sends dashboard queries to the Evelyn API.
/// </summary>
public sealed class EvelynApiClient(HttpClient httpClient)
{
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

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
    /// Sends a natural-language question to the streaming API and reports safe progress labels as they arrive.
    /// </summary>
    public async Task<QueryResponse> AskStreamingAsync(string question, string? conversationId = null, Func<QueryProgress, Task>? progressHandler = null,
        CancellationToken cancellationToken = default)
    {
        // Response headers are returned as soon as the SSE connection is established; the body is
        // intentionally consumed incrementally below.
        using var request = new HttpRequestMessage(HttpMethod.Post, "api/query/stream")
        {
            Content = JsonContent.Create(new QueryRequest(question, conversationId)),
        };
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
        QueryResponse? result = null;

        // Process one complete SSE data field after the blank-line event delimiter is observed.
        async Task ProcessEventAsync()
        {
            if (data.Length == 0)
            {
                return;
            }

            var payload = JsonSerializer.Deserialize<QueryStreamPayload>(data.ToString(), JsonOptions)
                ?? throw new InvalidOperationException("The streaming API returned an empty event.");
            data.Clear();

            // Progress is forwarded to the UI; answer and error events terminate or fail the request.
            switch (payload.Type)
            {
                case "Progress" when payload.Phase is not null && payload.Label is not null:
                    if (progressHandler is not null)
                    {
                        await progressHandler(new QueryProgress(payload.QueryId, payload.Phase, payload.Label));
                    }
                    break;
                case "Answer":
                    result = new QueryResponse(payload.Answer ?? string.Empty, payload.ConversationId);
                    break;
                case "Error":
                    if (payload.Code == "conversation_expired")
                    {
                        throw new HttpRequestException(
                            payload.Message ?? "The streaming API returned an expired conversation.",
                            inner: null,
                            HttpStatusCode.NotFound);
                    }

                    throw new InvalidOperationException(payload.Message ?? "The streaming API returned an error.");
                default:
                    throw new InvalidOperationException($"The streaming API returned an unsupported event type '{payload.Type}'.");
            }
        }

        // SSE is line-oriented: comments are ignored, data lines are accumulated, and an empty
        // line marks the end of one event.
        while (await reader.ReadLineAsync(cancellationToken) is { } line)
        {
            if (line.Length == 0)
            {
                await ProcessEventAsync();
                if (result is not null)
                {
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

        if (result is null && data.Length > 0)
        {
            // Process a final event even if the server closes without an additional blank line.
            await ProcessEventAsync();
        }

        return result
            ?? throw new InvalidOperationException("The streaming API closed before returning a query result.");
    }

    /// <summary>
    /// Represents the dashboard-facing query response payload.
    /// </summary>
    /// <param name="Answer">The agent's answer text.</param>
    /// <param name="ConversationId">The provider-managed conversation identifier, when available.</param>
    public sealed record QueryResponse(string Answer, string? ConversationId);

    /// <summary>
    /// Represents a safe progress update received while a query is running.
    /// </summary>
    public sealed record QueryProgress(Guid QueryId, string Phase, string Label);

    private sealed record QueryRequest(string Question, string? ConversationId);

    private sealed record QueryStreamPayload(
        string Type,
        Guid QueryId,
        string? Phase,
        string? Label,
        string? Answer,
        string? ConversationId,
        string? Code,
        string? Message);
}
