using System.Net.Http.Json;

namespace Summerdawn.Evelyn.Dashboard.Services;

/// <summary>
/// Sends dashboard queries to the Evelyn API.
/// </summary>
public sealed class EvelynApiClient(HttpClient httpClient)
{
    /// <summary>
    /// Sends a natural-language question to the API and returns the agent response.
    /// </summary>
    public async Task<string> AskAsync(string question, CancellationToken cancellationToken = default)
    {
        using var response = await httpClient.PostAsJsonAsync(
            "api/query", new QueryRequest(question), cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            string error = await response.Content.ReadAsStringAsync(cancellationToken);
            throw new HttpRequestException(
                string.IsNullOrWhiteSpace(error)
                    ? $"The API returned {(int)response.StatusCode} ({response.ReasonPhrase})."
                    : error.Trim(),
                inner: null,
                response.StatusCode);
        }

        var payload = await response.Content.ReadFromJsonAsync<QueryResponse>(cancellationToken);
        return payload?.Answer
            ?? throw new InvalidOperationException("The API response did not contain an answer.");
    }

    private sealed record QueryRequest(string Question);

    private sealed record QueryResponse(string Answer);
}
