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
    public async Task<AssistantResponse> AskAsync(string question, string? conversationId = null, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync("api/assistant", new AssistantRequest(question, conversationId), cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(string.IsNullOrWhiteSpace(error)
                    ? $"The API returned {(int)response.StatusCode} ({response.ReasonPhrase})."
                    : error.Trim(),
                inner: null,
                response.StatusCode);
        }

        var payload = await response.Content.ReadFromJsonAsync<AssistantResponse>(cancellationToken);
        return payload
            ?? throw new InvalidOperationException("The API response did not contain an assistant response.");
    }

    /// <summary>
    /// Lists federation grants without their API keys.
    /// </summary>
    public async Task<IReadOnlyList<FederationGrantSummary>> ListFederationGrantsAsync(CancellationToken cancellationToken = default) =>
        await GetRequiredAsync<IReadOnlyList<FederationGrantSummary>>("api/federation/grants", cancellationToken);

    /// <summary>
    /// Creates a federation grant and returns its administrator details, including its API key.
    /// </summary>
    public async Task<FederationGrantDetails> CreateFederationGrantAsync(string name, string policyText, CancellationToken cancellationToken = default) =>
        await SendRequiredAsync<FederationGrantDetails>(HttpMethod.Post, "api/federation/grants", new FederationGrantRequest(name, policyText), cancellationToken);

    /// <summary>
    /// Gets a federation grant and its API key for the administrator.
    /// </summary>
    public async Task<FederationGrantDetails> GetFederationGrantAsync(string id, CancellationToken cancellationToken = default) =>
        await GetRequiredAsync<FederationGrantDetails>($"api/federation/grants/{Uri.EscapeDataString(id)}", cancellationToken);

    /// <summary>
    /// Updates a federation grant without rotating its API key.
    /// </summary>
    public async Task<FederationGrantSummary> UpdateFederationGrantAsync(string id, string name, string policyText, CancellationToken cancellationToken = default) =>
        await SendRequiredAsync<FederationGrantSummary>(HttpMethod.Put, $"api/federation/grants/{Uri.EscapeDataString(id)}",
            new FederationGrantRequest(name, policyText), cancellationToken);

    /// <summary>
    /// Deletes a federation grant.
    /// </summary>
    public async Task DeleteFederationGrantAsync(string id, CancellationToken cancellationToken = default) =>
        await SendNoContentAsync(HttpMethod.Delete, $"api/federation/grants/{Uri.EscapeDataString(id)}", cancellationToken);

    /// <summary>
    /// Lists federation peers without their API keys.
    /// </summary>
    public async Task<IReadOnlyList<FederationPeerSummary>> ListFederationPeersAsync(CancellationToken cancellationToken = default) =>
        await GetRequiredAsync<IReadOnlyList<FederationPeerSummary>>("api/federation/peers", cancellationToken);

    /// <summary>
    /// Gets one federation peer with its administrator-editable API key.
    /// </summary>
    public async Task<FederationPeerDetails> GetFederationPeerAsync(string id, CancellationToken cancellationToken = default) =>
        await GetRequiredAsync<FederationPeerDetails>($"api/federation/peers/{Uri.EscapeDataString(id)}", cancellationToken);

    /// <summary>
    /// Validates and creates a federation peer.
    /// </summary>
    public async Task<FederationPeerDetails> CreateFederationPeerAsync(string name, string endpointUrl, string apiKey, bool skipValidation = false,
        CancellationToken cancellationToken = default) =>
        await SendRequiredAsync<FederationPeerDetails>(HttpMethod.Post, "api/federation/peers",
            new FederationPeerRequest(name, endpointUrl, apiKey, skipValidation), cancellationToken);

    /// <summary>
    /// Validates and updates a federation peer.
    /// </summary>
    public async Task<FederationPeerDetails> UpdateFederationPeerAsync(string id, string name, string endpointUrl, string apiKey, bool skipValidation = false,
        CancellationToken cancellationToken = default) =>
        await SendRequiredAsync<FederationPeerDetails>(HttpMethod.Put, $"api/federation/peers/{Uri.EscapeDataString(id)}",
            new FederationPeerRequest(name, endpointUrl, apiKey, skipValidation), cancellationToken);

    /// <summary>
    /// Deletes a federation peer.
    /// </summary>
    public async Task DeleteFederationPeerAsync(string id, CancellationToken cancellationToken = default) =>
        await SendNoContentAsync(HttpMethod.Delete, $"api/federation/peers/{Uri.EscapeDataString(id)}", cancellationToken);

    /// <summary>
    /// Sends a natural-language question to the AG-UI agent and reports protocol events as they arrive.
    /// </summary>
    public async Task<AssistantResponse> AskAgentStreamingAsync(string question, string? conversationId = null,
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
            ? new AssistantResponse(answer.ToString(), responseThreadId)
            : throw new InvalidOperationException("The AG-UI stream closed before the run finished.");
    }

    private async Task<T> GetRequiredAsync<T>(string requestUri, CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync(requestUri, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("The API response did not contain the expected data.");
    }

    private async Task<T> SendRequiredAsync<T>(HttpMethod method, string requestUri, object payload, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, requestUri)
        {
            Content = JsonContent.Create(payload, options: JsonOptions),
        };
        using var response = await httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
        return await response.Content.ReadFromJsonAsync<T>(JsonOptions, cancellationToken)
            ?? throw new InvalidOperationException("The API response did not contain the expected data.");
    }

    private async Task SendNoContentAsync(HttpMethod method, string requestUri, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, requestUri);
        using var response = await httpClient.SendAsync(request, cancellationToken);
        await EnsureSuccessAsync(response, cancellationToken);
    }

    private static async Task EnsureSuccessAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        if (response.IsSuccessStatusCode)
        {
            return;
        }

        string error = await response.Content.ReadAsStringAsync(cancellationToken);
        throw new HttpRequestException(
            string.IsNullOrWhiteSpace(error) ? $"The API returned {(int)response.StatusCode} ({response.ReasonPhrase})." : error.Trim(),
            inner: null,
            response.StatusCode);
    }

    /// <summary>
    /// Represents the dashboard-facing assistant response payload.
    /// </summary>
    /// <param name="Answer">The agent's answer text.</param>
    /// <param name="ConversationId">The provider-managed conversation identifier, when available.</param>
    public sealed record AssistantResponse(string Answer, string? ConversationId);

    /// <summary>
    /// Represents one safe AG-UI event received while the assistant agent is running.
    /// </summary>
    public sealed record AgentStreamEvent(
        string Type,
        string? ThreadId,
        string? RunId,
        string? MessageId,
        string? Delta,
        string? ToolCallId,
        string? ToolCallName,
        [property: JsonConverter(typeof(StringOrJsonElementConverter))] string? Content,
        string? Code,
        string? Message);

    private sealed record AssistantRequest(string Question, string? ConversationId);

    private sealed record AgentRequest(string? ThreadId, string RunId, IReadOnlyList<AgentUserMessage> Messages);

    private sealed record AgentUserMessage(string Id, string Content)
    {
        public string Role => "user";
    }

    /// <summary>
    /// Represents a federation grant without its API key.
    /// </summary>
    public sealed record FederationGrantSummary(string Id, string Name, string PolicyText, DateTime CreatedUtc, DateTime LastUpdatedUtc);

    /// <summary>
    /// Represents a federation grant including the API key displayed to an administrator.
    /// </summary>
    public sealed record FederationGrantDetails(string Id, string Name, string PolicyText, string ApiKey, DateTime CreatedUtc, DateTime LastUpdatedUtc);

    /// <summary>
    /// Represents a federation peer summary without its API key.
    /// </summary>
    public sealed record FederationPeerSummary(string Id, string Name, string EndpointUrl, string? PolicyText, DateTime CreatedUtc, DateTime LastUpdatedUtc);

    /// <summary>
    /// Represents a federation peer including its administrator-editable API key.
    /// </summary>
    public sealed record FederationPeerDetails(string Id, string Name, string EndpointUrl, string ApiKey, string? PolicyText, DateTime CreatedUtc, DateTime LastUpdatedUtc);

    private sealed record FederationGrantRequest(string Name, string PolicyText);

    private sealed record FederationPeerRequest(string Name, string EndpointUrl, string ApiKey, bool SkipValidation);

    private sealed class StringOrJsonElementConverter : JsonConverter<string?>
    {
        public override string? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                return reader.GetString();
            }

            using var document = JsonDocument.ParseValue(ref reader);
            return document.RootElement.GetRawText();
        }

        public override void Write(Utf8JsonWriter writer, string? value, JsonSerializerOptions options) =>
            writer.WriteStringValue(value);
    }
}
