using Microsoft.Extensions.AI;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Agents;


/// <summary>
/// Creates runtime chat clients from configured agent types and named providers.
/// </summary>
public sealed class ChatClientFactory(IOptions<AgentOptions> options, IHttpClientFactory httpClientFactory, ILoggerFactory loggerFactory) : IDisposable
{
    private readonly IReadOnlyDictionary<AgentType, string> agentProviders = options.Value.Types
        .ToDictionary(pair => pair.Key, pair => pair.Value.Provider);
    private readonly AgentProviderRegistry providerRegistry = new(options.Value.Providers, httpClientFactory, loggerFactory);

    /// <summary>
    /// Creates the chat client configured for the specified agent type.
    /// </summary>
    /// <param name="agentType">The agent type from <c>agents.json</c>.</param>
    /// <param name="model">The provider model or deployment name configured for the agent type.</param>
    public IChatClient CreateChatClient(AgentType agentType, string model)
    {
        return providerRegistry.CreateChatClient(GetProviderKey(agentType), model);
    }

    /// <summary>
    /// Tries to create a provider-hosted conversation for the specified agent type.
    /// </summary>
    /// <param name="agentType">The agent type key from <c>agents.json</c>.</param>
    /// <param name="cancellationToken">Cancels the conversation creation request.</param>
    /// <returns>A provider conversation ID, or <see langword="null"/> when the provider does not support hosted conversations.</returns>
    public Task<string?> TryCreateConversationIdAsync(AgentType agentType, CancellationToken cancellationToken = default)
    {
        return providerRegistry.TryCreateConversationIdAsync(GetProviderKey(agentType), cancellationToken);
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
