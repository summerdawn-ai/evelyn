using System.Net;
using System.Net.Http.Json;

using Summerdawn.Evelyn.App.Models;

namespace Summerdawn.Evelyn.App.Services;

/// <summary>
/// Sends connection probes and chat queries to the Evelyn API.
/// </summary>
public sealed class EvelynApiClient(HttpClient httpClient)
{
    /// <summary>
    /// Probes the configured API endpoint to confirm the host is reachable.
    /// </summary>
    public async Task<ConnectionProbeResult> ProbeAsync(ConnectionSettings connectionSettings, CancellationToken cancellationToken = default)
    {
        var endpointUri = BuildEndpointUri(connectionSettings);
        using var request = new HttpRequestMessage(HttpMethod.Get, endpointUri);
        AddAuthenticationHeader(request, connectionSettings);

        try
        {
            using var response = await httpClient.SendAsync(request, cancellationToken);
            bool isReachable = response.StatusCode is HttpStatusCode.MethodNotAllowed or HttpStatusCode.BadRequest or HttpStatusCode.Unauthorized
                or HttpStatusCode.Forbidden or HttpStatusCode.OK;
            string message = isReachable
                ? $"Connected to {connectionSettings.BaseUrl}"
                : $"The API endpoint responded with {(int)response.StatusCode} ({response.ReasonPhrase}).";
            return new ConnectionProbeResult(isReachable, response.StatusCode, message);
        }
        catch (HttpRequestException ex)
        {
            string message = $"Couldn't reach {endpointUri}: {ex.Message}";
            if (!string.IsNullOrWhiteSpace(ex.InnerException?.Message))
            {
                message = $"{message} ({ex.InnerException.Message})";
            }

            return new ConnectionProbeResult(false, ex.StatusCode, message);
        }
    }

    /// <summary>
    /// Sends a natural-language question to the Evelyn API.
    /// </summary>
    public async Task<QueryResponse> AskAsync(ConnectionSettings connectionSettings, string question, string? conversationId = null,
        CancellationToken cancellationToken = default)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, BuildEndpointUri(connectionSettings))
        {
            Content = JsonContent.Create(new QueryRequest(question, conversationId)),
        };
        AddAuthenticationHeader(request, connectionSettings);

        using var response = await httpClient.SendAsync(request, cancellationToken);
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
        return payload ?? throw new InvalidOperationException("The API response did not contain a query result.");
    }

    /// <summary>
    /// Determines whether the API error indicates the current provider conversation has expired.
    /// </summary>
    public static bool IsExpiredConversationError(HttpRequestException exception)
    {
        if (exception.StatusCode is HttpStatusCode.NotFound)
        {
            return true;
        }

        if (exception.StatusCode is not HttpStatusCode.InternalServerError)
        {
            return false;
        }

        string message = exception.Message;
        return message.Contains("previous_response_id", StringComparison.OrdinalIgnoreCase)
            || message.Contains("invalid_request_error", StringComparison.OrdinalIgnoreCase)
            || message.Contains("invalid_value", StringComparison.OrdinalIgnoreCase)
            || message.Contains("begins with 'resp'", StringComparison.OrdinalIgnoreCase)
            || message.Contains("does not exist", StringComparison.OrdinalIgnoreCase)
            || message.Contains("doesn't exist", StringComparison.OrdinalIgnoreCase);
    }

    private static Uri BuildEndpointUri(ConnectionSettings connectionSettings) => new(new Uri(connectionSettings.BaseUrl), "api/query");

    private static void AddAuthenticationHeader(HttpRequestMessage request, ConnectionSettings connectionSettings)
    {
        if (!string.IsNullOrWhiteSpace(connectionSettings.ApiKey))
        {
            request.Headers.TryAddWithoutValidation("X-Api-Key", connectionSettings.ApiKey);
        }
    }
}
