using System.Net.Http.Json;

namespace Summerdawn.Evelyn.Dashboard.Services;

/// <summary>
/// Sends dashboard queries to the Evelyn API.
/// </summary>
public sealed class EvelynApiClient(HttpClient httpClient)
{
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
    /// Represents the dashboard-facing query response payload.
    /// </summary>
    /// <param name="Answer">The agent's answer text.</param>
    /// <param name="ConversationId">The provider-managed conversation identifier, when available.</param>
    public sealed record QueryResponse(string Answer, string? ConversationId);

    private sealed record QueryRequest(string Question, string? ConversationId);
}
