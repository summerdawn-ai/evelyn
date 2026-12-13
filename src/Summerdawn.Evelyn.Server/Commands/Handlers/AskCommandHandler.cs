using Microsoft.Extensions.Options;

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
    internal async Task RunAsync(string question, string? conversationId, bool remote, string? peerName, CancellationToken cancellationToken)
    {
        string answer;
        string? responseConversationId;
        if (remote)
        {
            // Validate that remote endpoint is set.
            var options = services.GetRequiredService<IOptions<A2AClientOptions>>().Value;
            CommandValidationException.ThrowIf(string.IsNullOrWhiteSpace(options.Endpoint), "Option '--remote' requires that 'Evelyn__Remote__Endpoint' is set.");

            var response = await services.GetRequiredService<A2AClient>().AskAsync(question, conversationId, cancellationToken);
            answer = response.Answer;
            responseConversationId = response.ConversationId;
        }
        else if (!string.IsNullOrWhiteSpace(peerName))
        {
            // Validate peer name.
            var peer = await services.GetRequiredService<FederationService>().GetPeerByNameAsync(peerName, cancellationToken);
            CommandValidationException.ThrowIf(peer is null, $"Option '--peer' is invalid. No peer '{peerName}' is configured.");

            var response = await services.GetRequiredService<A2AClient>()
                .AskAsync(peer!.EndpointUrl, peer.ApiKey, question, conversationId, cancellationToken);
            answer = response.Answer;
            responseConversationId = response.ConversationId;
        }
        else
        {
            var response = await services.GetRequiredService<LocalInteractionCapture>().TryRunAsync(question, conversationId, cancellationToken)
                ?? await services.GetRequiredService<AssistantService>().AskAsync(question, conversationId, cancellationToken);
            answer = response.Answer;
            responseConversationId = response.ConversationId;
        }

        logger.LogInformation("Completed assistant request with answer {Answer} and conversation {ConversationId}.", answer, responseConversationId);
    }
}
