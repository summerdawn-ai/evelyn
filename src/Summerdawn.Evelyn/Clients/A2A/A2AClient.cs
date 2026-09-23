using System.Text.Json;

using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Clients;

/// <summary>
/// Sends non-streaming questions to A2A endpoints.
/// </summary>
public sealed class A2AClient(HttpClient httpClient, IOptions<RemoteOptions> remoteOptions)
{
    /// <summary>
    /// Sends a question to the configured remote Evelyn A2A endpoint.
    /// </summary>
    public Task<A2AAskResult> AskAsync(string question, string? conversationId, CancellationToken cancellationToken)
    {
        var options = remoteOptions.Value;
        string endpointUrl = RequireConfiguredEndpoint(options.Endpoint);
        string? apiKey = options.Authentication.Mode switch
        {
            AuthenticationMode.None => null,
            AuthenticationMode.ApiKey => RequireApiKey(options.Authentication.ApiKey),
            _ => throw new InvalidOperationException($"Unsupported Evelyn remote authentication mode '{options.Authentication.Mode}'."),
        };

        return AskAsync(endpointUrl, apiKey, question, conversationId, cancellationToken);
    }

    /// <summary>
    /// Sends a question to an explicit A2A endpoint with an optional API key for this request only.
    /// </summary>
    public async Task<A2AAskResult> AskAsync(string endpointUrl, string? apiKey, string question, string? conversationId,
        CancellationToken cancellationToken)
    {
        var request = new A2ARequest(new MessagePayload(
            Guid.NewGuid().ToString("N"),
            "ROLE_USER",
            conversationId,
            [new Part("text", question)]));
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{NormalizeEndpoint(endpointUrl)}/message:send")
        {
            Content = new StringContent(JsonSerializer.Serialize(request, JsonSerializerOptions.Web), System.Text.Encoding.UTF8, "application/json"),
        };
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            httpRequest.Headers.Add("X-Api-Key", apiKey);
        }

        using var response = await httpClient.SendAsync(httpRequest, cancellationToken);
        response.EnsureSuccessStatusCode();
        using var document = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken), cancellationToken: cancellationToken);

        return ParseAskResponse(document.RootElement);
    }

    /// <summary>
    /// Gets a remote federation peer's authenticated policy.
    /// </summary>
    /// <param name="endpointUrl">The peer's federation A2A endpoint.</param>
    /// <param name="apiKey">The API key used to authenticate the policy request.</param>
    /// <param name="cancellationToken">The token used to cancel the request.</param>
    /// <returns>The policy returned by the peer.</returns>
    public async Task<FederationPolicyResponse> GetPolicyAsync(string endpointUrl, string apiKey, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{NormalizeEndpoint(endpointUrl)}/policy");
        request.Headers.Add("X-Api-Key", apiKey);

        using var response = await httpClient.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        await using var responseStream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await JsonSerializer.DeserializeAsync<FederationPolicyResponse>(responseStream, JsonSerializerOptions.Web, cancellationToken)
            ?? throw new InvalidOperationException("The federation policy response was empty.");
    }

    private static string RequireConfiguredEndpoint(string? endpointUrl)
    {
        try
        {
            return NormalizeEndpoint(endpointUrl);
        }
        catch (ArgumentException exception)
        {
            throw new InvalidOperationException(
                "Evelyn:Remote:Endpoint must be configured as an absolute HTTP or HTTPS A2A endpoint without a query string or fragment.",
                exception);
        }
    }

    private static string NormalizeEndpoint(string? endpointUrl)
    {
        if (!Uri.TryCreate(endpointUrl, UriKind.Absolute, out var endpoint)
            || (endpoint.Scheme != Uri.UriSchemeHttp && endpoint.Scheme != Uri.UriSchemeHttps)
            || !string.IsNullOrEmpty(endpoint.Query)
            || !string.IsNullOrEmpty(endpoint.Fragment))
        {
            throw new ArgumentException("The A2A endpoint must be an absolute HTTP or HTTPS URL without a query string or fragment.", nameof(endpointUrl));
        }

        return endpoint.AbsoluteUri.TrimEnd('/');
    }

    private static string RequireApiKey(string? apiKey) => !string.IsNullOrWhiteSpace(apiKey)
        ? apiKey
        : throw new InvalidOperationException("Evelyn:Remote:Authentication:ApiKey must be configured when remote authentication mode is ApiKey.");

    private static A2AAskResult ParseAskResponse(JsonElement root)
    {
        if (!root.TryGetProperty("message", out var message)
            || !message.TryGetProperty("parts", out var parts)
            || parts.ValueKind != JsonValueKind.Array)
        {
            throw new InvalidOperationException("The remote A2A response did not contain a message.");
        }

        string answer = string.Join(
            Environment.NewLine,
            parts.EnumerateArray()
                .Where(part => part.TryGetProperty("text", out _))
                .Select(part => part.GetProperty("text").GetString())
                .Where(text => !string.IsNullOrWhiteSpace(text)));
        if (string.IsNullOrWhiteSpace(answer))
        {
            throw new InvalidOperationException("The remote A2A response did not contain text.");
        }

        string? conversationId = message.TryGetProperty("contextId", out var returnedContext)
            ? returnedContext.GetString()
            : null;
        return new A2AAskResult(answer, conversationId);
    }

    private sealed record A2ARequest(MessagePayload Message);

    private sealed record MessagePayload(string MessageId, string Role, string? ContextId, IReadOnlyList<Part> Parts);

    private sealed record Part(string Kind, string Text);
}
