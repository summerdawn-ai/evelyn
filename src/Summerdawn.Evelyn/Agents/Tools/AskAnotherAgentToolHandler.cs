using System.Net.Http.Json;
using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Database.App;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Defines the tool that lets the internal agent ask another person's Evelyn agent a question over A2A.
/// </summary>
/// <remarks>
/// Peer names, endpoints, and API keys come from the application database, so credentials stay inside the
/// tool and never appear in the prompt or in the model's arguments.
/// </remarks>
internal static class AskAnotherAgentToolHandler
{
    /// <summary>
    /// Identifies the named <see cref="HttpClient"/> used for outbound peer A2A calls.
    /// </summary>
    internal const string PeerHttpClientName = "evelyn-peer-a2a";

    private static readonly JsonSerializerOptions ResponseSerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Creates the peer-agent function using dependencies from the caller's scope.
    /// </summary>
    internal static AIFunction Create(IServiceProvider services)
    {
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<EvelynAppDbContext>>();
        var httpClientFactory = services.GetRequiredService<IHttpClientFactory>();
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(nameof(AskAnotherAgentToolHandler)) ?? NullLogger.Instance;

        async Task<string> AskAnotherAgent(string agentName, string question, string? conversationId = null, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(agentName))
            {
                throw new ArgumentException("agentName is required and must name an available external agent.", nameof(agentName));
            }

            if (string.IsNullOrWhiteSpace(question))
            {
                throw new ArgumentException("question is required.", nameof(question));
            }

            await using var dbContext = await dbContextFactory.CreateDbContextAsync(cancellationToken);
            var match = await dbContext.FederationPeers
                .AsNoTracking()
                .SingleOrDefaultAsync(peer => EF.Functions.Collate(peer.Name, "NOCASE") == agentName, cancellationToken)
                ?? throw new ArgumentException($"No external agent named '{agentName}' is currently available.", nameof(agentName));

            logger.LogInformation("Asking external agent {PeerName} at {PeerEndpoint} one question.", match.Name, match.EndpointUrl);

            var httpClient = httpClientFactory.CreateClient(PeerHttpClientName);
            using var request = new HttpRequestMessage(HttpMethod.Post, $"{match.EndpointUrl.TrimEnd('/')}/message:send")
            {
                Content = JsonContent.Create(new
                {
                    message = new
                    {
                        messageId = Guid.NewGuid().ToString("N"),
                        role = "ROLE_USER",
                        contextId = conversationId,
                        parts = new[] { new { kind = "text", text = question } },
                    },
                }),
            };
            request.Headers.Add("X-Api-Key", match.ApiKey);

            using var response = await httpClient.SendAsync(request, cancellationToken);
            string body = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                logger.LogWarning("External agent {PeerName} returned status {StatusCode}.", match.Name, (int)response.StatusCode);
                throw new InvalidOperationException($"The agent of '{match.Name}' rejected the request with status {(int)response.StatusCode}.");
            }

            var peerResponse = ExtractResponse(body);
            return JsonSerializer.Serialize(new { agent = match.Name, answer = peerResponse.Answer, peerResponse.ConversationId }, ResponseSerializerOptions);
        }

        const string askAnotherAgentDescription =
            "Ask another person's Evelyn agent a question over the A2A protocol. "
            + "The 'agentName' parameter is the friendly name of an available external agent. "
            + "The 'question' parameter is the natural-language question to forward. "
            + "The optional 'conversationId' parameter resumes a previous conversation with the selected agent. "
            + "The other agent only exposes what its owner approved through federation, so a refusal is a normal answer.";

        return AIFunctionFactory.Create(AskAnotherAgent, name: "ask_another_agent", description: askAnotherAgentDescription);
    }

    /// <summary>
    /// Extracts the response text and conversation identifier from an A2A message response.
    /// </summary>
    private static PeerResponse ExtractResponse(string responseBody)
    {
        try
        {
            using var document = JsonDocument.Parse(responseBody);
            if (document.RootElement.TryGetProperty("message", out var message) &&
                message.TryGetProperty("parts", out var parts) &&
                parts.ValueKind == JsonValueKind.Array)
            {
                string text = string.Join(
                    Environment.NewLine,
                    parts.EnumerateArray()
                        .Where(part => part.TryGetProperty("text", out _))
                        .Select(part => part.GetProperty("text").GetString()));
                if (!string.IsNullOrWhiteSpace(text))
                {
                    string? conversationId = message.TryGetProperty("contextId", out var contextId) ? contextId.GetString() : null;
                    return new(text, conversationId);
                }
            }
        }
        catch (JsonException)
        {
            // A non-JSON body is still useful to the model as raw text.
        }

        return new(responseBody, null);
    }

    private sealed record PeerResponse(string Answer, string? ConversationId);
}
