using System.ClientModel.Primitives;

using Microsoft.Extensions.AI;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Creates runtime chat clients from configured agent types and named providers.
/// </summary>
public sealed class ChatClientFactory(IHttpClientFactory httpClientFactory, Func<string, AuthenticationPolicy>? chatGptPolicyFactory,
    ILoggerFactory loggerFactory, IOptions<AgentFactoryOptions> options) : IDisposable
{
    private readonly IReadOnlyDictionary<AgentType, string> agentProviders = options.Value.Types
        .ToDictionary(pair => pair.Key, pair => pair.Value.Provider);
    private readonly AgentProviderRegistry providerRegistry = new(options.Value.Providers, httpClientFactory, chatGptPolicyFactory, loggerFactory);

    /// <summary>
    /// Creates the chat client configured for the specified agent type.
    /// </summary>
    /// <param name="agentType">The agent type from <c>agents.json</c>.</param>
    /// <param name="model">The provider model or deployment name configured for the agent type.</param>
    public IChatClient CreateChatClient(AgentType agentType, string model)
    {
        // Reject Sign in with ChatGPT for Federation because peer requests cannot use the owner's ChatGPT plan.
        if (agentType == AgentType.Federation && AgentProviderValidation.GetFederationProviderError(options.Value) is { } error)
        {
            throw new InvalidOperationException(error);
        }

        return providerRegistry.CreateChatClient(GetProviderKey(agentType), model);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        providerRegistry.Dispose();
    }

    /// <summary>
    /// Gets the configured provider key for an agent type.
    /// </summary>
    private string GetProviderKey(AgentType agentType)
    {
        if (!agentProviders.TryGetValue(agentType, out string? providerKey))
        {
            throw new ArgumentException(
                $"No agent type defined for key '{agentType}'. Configure 'Evelyn:Agents:Types' and ensure the agent type exists.",
                nameof(agentType));
        }

        return providerKey;
    }
}
