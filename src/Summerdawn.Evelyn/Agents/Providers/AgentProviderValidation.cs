using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Checks provider settings shared by the CLI and the agent client factory.
/// </summary>
public static class AgentProviderValidation
{
    /// <summary>
    /// Checks whether Sign in with ChatGPT is configured with the correct Responses endpoint.
    /// </summary>
    /// <returns>An error message for an invalid endpoint, or <see langword="null"/> for a valid endpoint or another credential type.</returns>
    public static string? GetChatGptEndpointError(ResponsesProviderDefinition provider) =>
        provider.UsesChatGpt && provider.BaseUrl != ChatGptAuthenticationSession.ResponsesEndpoint
            ? $"Sign in with ChatGPT requires the exact Responses endpoint '{ChatGptAuthenticationSession.ResponsesEndpoint}'."
            : null;
}
