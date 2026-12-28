using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Checks provider settings shared by the CLI, API, and agent client factory.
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

    /// <summary>
    /// Checks whether the Federation agent is assigned a provider that uses Sign in with ChatGPT, which is not allowed.
    /// </summary>
    public static string? GetFederationProviderError(AgentFactoryOptions options)
    {
        // Leave missing providers to normal configuration handling. Only trying to use Sign in with ChatGPT disables incoming Federation.
        if (options.Types.TryGetValue(AgentType.Federation, out var agent) &&
            options.Providers.TryGetValue(agent.Provider, out var provider) && provider is ResponsesProviderDefinition { UsesChatGpt: true })
        {
            return $"Incoming Federation is disabled because provider '{agent.Provider}' uses Sign in with ChatGPT. Assign Federation a different provider.";
        }

        return null;
    }
}
