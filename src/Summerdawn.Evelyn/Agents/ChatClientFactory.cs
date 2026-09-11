using System.ClientModel;

using Microsoft.Extensions.AI;

using OpenAI;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Agents;


/// <summary>
/// Creates runtime chat clients from configured agent types and named providers.
/// </summary>
public sealed class ChatClientFactory(IOptions<AgentOptions> options) : IDisposable
{
    private readonly IDictionary<AgentType, AgentTypeConfig> agentTypes = options.Value.Types;
    private readonly IReadOnlyDictionary<string, NamedAgentProvider> providers = BuildProviders(options.Value.Providers);

    /// <summary>
    /// Gets the configured provider keys.
    /// </summary>
    public IReadOnlyCollection<string> ProviderKeys => providers.Keys.ToArray();

    /// <summary>
    /// Gets the configured agent type keys.
    /// </summary>
    public IReadOnlyCollection<AgentType> AgentTypeKeys => agentTypes.Keys.ToArray();

    /// <summary>
    /// Gets the OpenAI-compatible client for the named provider.
    /// </summary>
    /// <param name="providerKey">The configured provider key.</param>
    public OpenAIClient GetOpenAIClient(string providerKey)
    {
        return GetProvider(providerKey).OpenAIClient;
    }

    /// <summary>
    /// Creates the chat client configured for the specified agent type.
    /// </summary>
    /// <param name="agentType">The agent type from <c>agents.json</c>.</param>
    public IChatClient CreateChatClient(AgentType agentType)
    {
        var typeConfig = GetAgentType(agentType);
        return GetProvider(typeConfig.Provider).CreateChatClient(typeConfig.Model);
    }

    /// <summary>
    /// Tries to create a provider-hosted conversation for the specified agent type.
    /// </summary>
    /// <param name="agentType">The agent type key from <c>agents.json</c>.</param>
    /// <param name="cancellationToken">Cancels the conversation creation request.</param>
    /// <returns>A provider conversation ID, or <see langword="null"/> when the provider does not support hosted conversations.</returns>
    public Task<string?> TryCreateConversationIdAsync(AgentType agentType, CancellationToken cancellationToken = default)
    {
        var typeConfig = GetAgentType(agentType);
        return GetProvider(typeConfig.Provider).TryCreateConversationIdAsync(cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var provider in providers.Values)
        {
            provider.Dispose();
        }
    }

    /// <summary>
    /// Looks up the configured agent type and validates the provider and model fields.
    /// </summary>
    public AgentTypeConfig GetAgentType(AgentType agentType)
    {
        if (!agentTypes.TryGetValue(agentType, out var typeConfig))
        {
            throw new KeyNotFoundException(
                $"No agent type defined for key '{agentType}'. Configure 'Evelyn:Agents:Types' and ensure the agent type exists.");
        }

        if (string.IsNullOrWhiteSpace(typeConfig.Provider) || string.IsNullOrWhiteSpace(typeConfig.Model))
        {
            throw new InvalidOperationException($"Agent type '{agentType}' must define a provider key and model.");
        }

        return typeConfig;
    }

    /// <summary>
    /// Looks up the configured provider for the given provider key.
    /// </summary>
    private NamedAgentProvider GetProvider(string providerKey)
    {
        if (!providers.TryGetValue(providerKey, out var provider))
        {
            throw new KeyNotFoundException(
                $"No agent provider defined for key '{providerKey}'. Configure 'Evelyn:Agents:Providers' and ensure the agent type references a valid provider key.");
        }

        return provider;
    }

    /// <summary>
    /// Builds the named provider map from configuration.
    /// </summary>
    private static IReadOnlyDictionary<string, NamedAgentProvider> BuildProviders(IDictionary<string, AgentProviderOptions> configuredProviders)
    {
        if (configuredProviders.Count == 0)
        {
            throw new InvalidOperationException("No agent providers are configured. Configure 'Evelyn:Agents:Providers'.");
        }

        var providers = new Dictionary<string, NamedAgentProvider>(StringComparer.OrdinalIgnoreCase);

        foreach (var (providerKey, provider) in configuredProviders)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);
            ArgumentException.ThrowIfNullOrWhiteSpace(provider.BaseUrl);
            if (provider.Type is not AgentProviderType.FoundryProject)
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(provider.ApiKey);
            }

            if (provider.MaxConcurrentSessions is <= 0)
            {
                throw new InvalidOperationException($"Agent provider '{providerKey}' must set 'MaxConcurrentSessions' to a positive value when configured.");
            }

            if (provider.Type is AgentProviderType.FoundryProject)
            {
                providers[providerKey] = NamedAgentProvider.CreateFoundryProject(provider.BaseUrl, provider.Credential.CreateCredential(), CreateSessionGate(provider));
                continue;
            }

            var openAIClient = new OpenAIClient(new ApiKeyCredential(provider.ApiKey),
                new OpenAIClientOptions { Endpoint = NormalizeEndpoint(provider.BaseUrl, provider.Type) });
            var sessionGate = CreateSessionGate(provider);

            providers[providerKey] = provider.Type switch
            {
                AgentProviderType.Chat => NamedAgentProvider.CreateChatCompletions(openAIClient, sessionGate),
                AgentProviderType.Responses => NamedAgentProvider.CreateResponses(openAIClient, sessionGate),
                _ => throw new InvalidOperationException($"Agent provider '{providerKey}' uses unsupported type '{provider.Type}'.")
            };
        }

        return providers;
    }

    /// <summary>
    /// Creates the shared concurrency gate for a provider when one is configured.
    /// </summary>
    private static SemaphoreSlim? CreateSessionGate(AgentProviderOptions provider) => provider.MaxConcurrentSessions is int maxConcurrentSessions
        ? new SemaphoreSlim(maxConcurrentSessions, maxConcurrentSessions)
        : null;

    /// <summary>
    /// Normalizes provider URLs to the root endpoint expected by the OpenAI client constructors.
    /// </summary>
    private static Uri NormalizeEndpoint(string baseUrl, AgentProviderType providerType)
    {
        // The OpenAI client constructors target the provider root, and the SDK chooses the
        // concrete chat or responses route from the client type. If configuration already
        // points at /chat/completions or /responses, strip that suffix so we do not double-up
        // the route when constructing the client.
        var endpoint = new Uri(baseUrl, UriKind.Absolute);
        string normalizedPath = providerType switch
        {
            AgentProviderType.Chat => TrimKnownSuffix(endpoint.AbsolutePath, "/chat/completions"),
            AgentProviderType.Responses => TrimKnownSuffix(endpoint.AbsolutePath, "/responses"),
            _ => endpoint.AbsolutePath,
        };

        return new UriBuilder(endpoint)
        {
            Path = string.IsNullOrEmpty(normalizedPath) ? "/" : normalizedPath,
            Query = string.Empty,
        }.Uri;
    }

    /// <summary>
    /// Removes a known API suffix when configuration already points at a route instead of the root host.
    /// </summary>
    private static string TrimKnownSuffix(string path, string suffix)
    {
        if (!path.EndsWith(suffix, StringComparison.OrdinalIgnoreCase))
        {
            return path;
        }

        string trimmed = path[..^suffix.Length];
        return string.IsNullOrEmpty(trimmed) ? "/" : trimmed;
    }

}
