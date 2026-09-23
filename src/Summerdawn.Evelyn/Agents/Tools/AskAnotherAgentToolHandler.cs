using System.Text.Json;

using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.AI;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Clients;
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
    private static readonly JsonSerializerOptions ResponseSerializerOptions = new(JsonSerializerDefaults.Web);

    /// <summary>
    /// Creates the peer-agent function using dependencies from the caller's scope.
    /// </summary>
    internal static AIFunction Create(IServiceProvider services)
    {
        var dbContextFactory = services.GetRequiredService<IDbContextFactory<EvelynAppDbContext>>();
        var a2aClient = services.GetRequiredService<A2AClient>();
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

            var peerResponse = await a2aClient.AskAsync(match.EndpointUrl, match.ApiKey, question, conversationId, cancellationToken);
            return JsonSerializer.Serialize(new { agent = match.Name, answer = peerResponse.Answer, peerResponse.ConversationId }, ResponseSerializerOptions);
        }

        string description = AgentResourceLoader.Load("Tools/Descriptions/ask-another-agent-description.md");
        return AIFunctionFactory.Create(AskAnotherAgent, name: "ask_another_agent", description: description);
    }

}
