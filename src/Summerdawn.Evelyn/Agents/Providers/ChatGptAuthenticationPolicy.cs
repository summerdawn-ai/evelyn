using System.ClientModel.Primitives;

using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Authenticates Responses requests with the current access token for the named ChatGPT provider.
/// </summary>
internal sealed class ChatGptAuthenticationPolicy(string providerName, ChatGptAuthenticationSession session) : AuthenticationPolicy
{
    public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int index) =>
        throw new NotSupportedException("ChatGPT requests require asynchronous authentication.");

    public override async ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int index)
    {
        // Check the final SDK request before reading any credentials. A configuration override must never redirect a plan token.
        if (message.Request.Method != "POST" || message.Request.Uri?.AbsoluteUri != ChatGptAuthenticationSession.ResponsesEndpoint)
        {
            throw new InvalidOperationException("ChatGPT credentials can only be sent to the OpenAI Responses endpoint.");
        }

        string token = await session.AcquireTokenAsync(providerName, message.CancellationToken);
        message.Request.Headers.Set("Authorization", $"Bearer {token}");
        await ProcessNextAsync(message, pipeline, index);
    }
}
