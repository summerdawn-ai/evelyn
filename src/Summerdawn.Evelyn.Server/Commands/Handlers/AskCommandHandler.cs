using Summerdawn.Evelyn.Assistant;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Federation;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Dispatches Server CLI questions to local, remote, or federated assistants.
/// </summary>
internal sealed class AskCommandHandler(IServiceProvider services, ILogger<AskCommandHandler> logger)
{
    /// <summary>
    /// Runs a question and logs the answer and conversation identifier.
    /// </summary>
    internal async Task RunAsync(string question, string? conversationId, bool remote, string? peerName,
        CancellationToken cancellationToken)
    {
        string answer;
        string? responseConversationId;
        if (remote)
        {
            var response = await services.GetRequiredService<A2AClient>().AskAsync(question, conversationId, cancellationToken);
            answer = response.Answer;
            responseConversationId = response.ConversationId;
        }
        else if (!string.IsNullOrWhiteSpace(peerName))
        {
            var peer = await services.GetRequiredService<FederationService>().GetPeerByNameAsync(peerName, cancellationToken)
                ?? throw new InvalidOperationException($"No federation peer named '{peerName}' is configured.");
            var response = await services.GetRequiredService<A2AClient>()
                .AskAsync(peer.EndpointUrl, peer.ApiKey, question, conversationId, cancellationToken);
            answer = response.Answer;
            responseConversationId = response.ConversationId;
        }
        else
        {
            var response = await services.GetRequiredService<AssistantService>().AskAsync(question, conversationId, cancellationToken);
            answer = response.Answer;
            responseConversationId = response.ConversationId;
        }

        logger.LogInformation("Completed assistant request with answer {Answer} and conversation {ConversationId}.", answer, responseConversationId);
    }
}
