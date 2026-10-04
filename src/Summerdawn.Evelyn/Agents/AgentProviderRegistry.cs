using System.ClientModel;
using System.ClientModel.Primitives;

using Azure.AI.Extensions.OpenAI;
using Azure.AI.Projects;

using Microsoft.Extensions.AI;

using OpenAI;

using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Agents;

// The OpenAI Responses bridge APIs remain marked experimental by the OpenAI package.
#pragma warning disable OPENAI001

/// <summary>
/// Creates and owns the configured provider operations shared by agent chat clients.
/// </summary>
internal sealed class AgentProviderRegistry(IDictionary<string, AgentProviderOptions> configuredProviders, IHttpClientFactory httpClientFactory, 
    ILoggerFactory loggerFactory) : IDisposable
{
    private readonly IReadOnlyDictionary<string, AgentProviderRegistration> registrations = BuildRegistrations(configuredProviders, httpClientFactory, loggerFactory);

    /// <summary>
    /// Creates a chat client for the specified configured provider and model.
    /// </summary>
    /// <param name="providerKey">The configured provider key.</param>
    /// <param name="model">The provider model or deployment name.</param>
    internal IChatClient CreateChatClient(string providerKey, string model)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(model);
        return GetRegistration(providerKey).CreateChatClient(model);
    }

    /// <summary>
    /// Tries to create a provider-hosted conversation for the specified configured provider.
    /// </summary>
    /// <param name="providerKey">The configured provider key.</param>
    /// <param name="cancellationToken">Cancels the conversation creation request.</param>
    /// <returns>A provider conversation ID, or <see langword="null"/> when the provider does not support hosted conversations.</returns>
    internal Task<string?> TryCreateConversationIdAsync(string providerKey, CancellationToken cancellationToken)
    {
        var tryCreateConversationId = GetRegistration(providerKey).TryCreateConversationIdAsync;
        return tryCreateConversationId is null ? Task.FromResult<string?>(null) : tryCreateConversationId(cancellationToken);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var registration in registrations.Values)
        {
            registration.SessionGate?.Dispose();
            registration.HttpClient.Dispose();
        }
    }

    #region Registration Lookup

    /// <summary>
    /// Looks up the registration for the given provider key.
    /// </summary>
    private AgentProviderRegistration GetRegistration(string providerKey)
    {
        if (!registrations.TryGetValue(providerKey, out var registration))
        {
            throw new KeyNotFoundException(
                $"No agent provider defined for key '{providerKey}'. Configure 'Evelyn:Agents:Providers' and ensure the agent type references a valid provider key.");
        }

        return registration;
    }

    #endregion

    #region Registration Construction

    /// <summary>
    /// Builds the provider registrations from configuration.
    /// </summary>
    private static Dictionary<string, AgentProviderRegistration> BuildRegistrations(IDictionary<string, AgentProviderOptions> configuredProviders,
        IHttpClientFactory httpClientFactory, ILoggerFactory loggerFactory)
    {
        if (configuredProviders.Count == 0)
        {
            throw new InvalidOperationException("No agent providers are configured. Configure 'Evelyn:Agents:Providers'.");
        }

        var registrations = new Dictionary<string, AgentProviderRegistration>(StringComparer.OrdinalIgnoreCase);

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

            // Resolve a client for each provider with the retry policy that was defined during dependency injection.
            var httpClient = httpClientFactory.CreateClient($"agents-{providerKey}");

            var sessionGate = CreateSessionGate(provider);
            registrations[providerKey] = provider.Type switch
            {
                AgentProviderType.Chat => CreateChatRegistration(provider, sessionGate, httpClient, loggerFactory),
                AgentProviderType.Responses => CreateResponsesRegistration(provider, sessionGate, httpClient, loggerFactory),
                AgentProviderType.FoundryProject => CreateFoundryProjectRegistration(provider, sessionGate, httpClient, loggerFactory),
                _ => throw new InvalidOperationException($"Agent provider '{providerKey}' uses unsupported type '{provider.Type}'.")
            };
        }

        return registrations;
    }

    /// <summary>
    /// Creates the registration for an OpenAI-compatible chat-completions provider.
    /// </summary>
    private static AgentProviderRegistration CreateChatRegistration(AgentProviderOptions provider, SemaphoreSlim? sessionGate,
        HttpClient httpClient, ILoggerFactory loggerFactory)
    {
        var client = CreateOpenAIClient(provider, httpClient, loggerFactory);
        return new(model => CreateThrottledChatClient(client.GetChatClient(model).AsIChatClient(), sessionGate), null, httpClient, sessionGate);
    }

    /// <summary>
    /// Creates the registration for an OpenAI-compatible Responses provider.
    /// </summary>
    private static AgentProviderRegistration CreateResponsesRegistration(AgentProviderOptions provider, SemaphoreSlim? sessionGate,
        HttpClient httpClient, ILoggerFactory loggerFactory)
    {
        var client = CreateOpenAIClient(provider, httpClient, loggerFactory);
        return new(model => CreateThrottledChatClient(client.GetResponsesClient().AsIChatClient(model), sessionGate), null, httpClient, sessionGate);
    }

    /// <summary>
    /// Creates the registration for a Microsoft Foundry project provider.
    /// </summary>
    private static AgentProviderRegistration CreateFoundryProjectRegistration(AgentProviderOptions provider, SemaphoreSlim? sessionGate,
        HttpClient httpClient, ILoggerFactory loggerFactory)
    {
        var projectClient = new AIProjectClient(new Uri(provider.BaseUrl, UriKind.Absolute), provider.Credential.CreateCredential(),
            new AIProjectClientOptions(AIProjectClientOptions.ServiceVersion.V1)
            {
                ClientLoggingOptions = new() { LoggerFactory = loggerFactory },

                // The factory's HTTP resilience handler owns retries and request timeouts.
                Transport = new HttpClientPipelineTransport(httpClient),
                RetryPolicy = new ClientRetryPolicy(0),
                NetworkTimeout = Timeout.InfiniteTimeSpan,
            });
        var openAIClient = projectClient.ProjectOpenAIClient;
        var conversationsClient = openAIClient.GetProjectConversationsClient();

        return new(
            // Foundry project endpoints require the project-scoped Responses client so the SDK
            // targets the project's model route rather than the account-level Responses route.
            model => CreateThrottledChatClient(openAIClient.GetProjectResponsesClientForModel(model).AsIChatClient(model), sessionGate),
            cancellationToken => CreateFoundryProjectConversationAsync(conversationsClient, cancellationToken),
            httpClient, sessionGate);
    }

    /// <summary>
    /// Creates the OpenAI-compatible client for a chat or Responses provider.
    /// </summary>
    private static OpenAIClient CreateOpenAIClient(AgentProviderOptions provider, HttpClient httpClient, ILoggerFactory loggerFactory) =>
        new(new ApiKeyCredential(provider.ApiKey),
            new OpenAIClientOptions
            {
                Endpoint = NormalizeEndpoint(provider.BaseUrl, provider.Type),
                ClientLoggingOptions = new() { LoggerFactory = loggerFactory },

                // The factory's HTTP resilience handler owns retries and request timeouts.
                Transport = new HttpClientPipelineTransport(httpClient),
                RetryPolicy = new ClientRetryPolicy(0),
                NetworkTimeout = Timeout.InfiniteTimeSpan,
            });

    #endregion

    #region Provider Utilities

    private static IChatClient CreateThrottledChatClient(IChatClient client, SemaphoreSlim? sessionGate) =>
        sessionGate is null ? client : new ThrottledChatClient(client, sessionGate);

    /// <summary>
    /// Creates the shared concurrency gate for a provider when one is configured.
    /// </summary>
    private static SemaphoreSlim? CreateSessionGate(AgentProviderOptions provider) => provider.MaxConcurrentSessions is int maxConcurrentSessions
        ? new SemaphoreSlim(maxConcurrentSessions, maxConcurrentSessions)
        : null;

    /// <summary>
    /// Creates an empty Microsoft Foundry project conversation through the project-scoped SDK client.
    /// </summary>
    private static async Task<string?> CreateFoundryProjectConversationAsync(ProjectConversationsClient conversationsClient, CancellationToken cancellationToken)
    {
        var conversation = await conversationsClient.CreateProjectConversationAsync(null, cancellationToken);
        return conversation.Value.Id;
    }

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

    #endregion

    #region Registration Shape

    private sealed record AgentProviderRegistration(Func<string, IChatClient> CreateChatClient,
        Func<CancellationToken, Task<string?>>? TryCreateConversationIdAsync, HttpClient HttpClient, SemaphoreSlim? SessionGate);

    #endregion
}
