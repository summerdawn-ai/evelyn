using System.ClientModel;
using System.ClientModel.Primitives;

using Azure.AI.Projects;

using Microsoft.Extensions.AI;

using OpenAI;
using OpenAI.Responses;

using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Agents;

// The OpenAI and Foundry SDKs mark their Responses bridge APIs as experimental.
#pragma warning disable OPENAI001, AAIP002

/// <summary>
/// Creates and owns the configured provider operations shared by agent chat clients.
/// </summary>
internal sealed class AgentProviderRegistry(IDictionary<string, IAgentProviderDefinition> configuredProviders, IHttpClientFactory httpClientFactory,
    Func<string, AuthenticationPolicy>? chatGptPolicyFactory, ILoggerFactory loggerFactory) : IDisposable
{
    private readonly IReadOnlyDictionary<string, AgentProviderRegistration> registrations =
        BuildRegistrations(configuredProviders, httpClientFactory, chatGptPolicyFactory, loggerFactory);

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

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var registration in registrations.Values)
        {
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
    private static Dictionary<string, AgentProviderRegistration> BuildRegistrations(IDictionary<string, IAgentProviderDefinition> configuredProviders,
        IHttpClientFactory httpClientFactory, Func<string, AuthenticationPolicy>? chatGptPolicyFactory, ILoggerFactory loggerFactory)
    {
        if (configuredProviders.Count == 0)
        {
            throw new InvalidOperationException("No agent providers are configured. Configure 'Evelyn:Agents:Providers'.");
        }

        var registrations = new Dictionary<string, AgentProviderRegistration>(StringComparer.OrdinalIgnoreCase);

        foreach (var (providerKey, provider) in configuredProviders)
        {
            ArgumentException.ThrowIfNullOrWhiteSpace(providerKey);

            // ChatGPT checks the exact endpoint on first use so a bad URL cannot prevent other providers from loading.
            if (provider is not ResponsesProviderDefinition { UsesChatGpt: true })
            {
                ArgumentException.ThrowIfNullOrWhiteSpace(provider.BaseUrl);
            }

            // Only these endpoints use the API key or anonymous credential settings. ChatGPT obtains tokens from its session.
            if (provider is ChatProviderDefinition or ResponsesProviderDefinition { UsesChatGpt: false })
            {
                GetOpenAICredential(provider).Validate($"Evelyn:Agents:Providers:{providerKey}:Credential");
            }

            // Resolve a client for each provider with the retry policy that was defined during dependency injection.
            var httpClient = httpClientFactory.CreateClient($"agents-{providerKey}");

            registrations[providerKey] = provider switch
            {
                ChatProviderDefinition chat => CreateChatRegistration(chat, httpClient, loggerFactory),
                ResponsesProviderDefinition { UsesChatGpt: false } responses => CreateResponsesRegistration(responses, httpClient, loggerFactory),
                ResponsesProviderDefinition chatGpt => CreateChatGptRegistration(chatGpt, httpClient, providerKey, chatGptPolicyFactory, loggerFactory),
                FoundryProjectProviderDefinition foundry => CreateFoundryProjectRegistration(foundry, httpClient, loggerFactory),
                _ => throw new InvalidOperationException($"Agent provider '{providerKey}' uses unsupported type '{provider.Type}'.")
            };
        }

        return registrations;
    }

    /// <summary>
    /// Creates the registration for an OpenAI-compatible chat-completions provider.
    /// </summary>
    private static AgentProviderRegistration CreateChatRegistration(ChatProviderDefinition provider, HttpClient httpClient, ILoggerFactory loggerFactory)
    {
        var client = CreateOpenAIClient(provider, httpClient, null, loggerFactory);
        return new(model => client.GetChatClient(model).AsIChatClient(), httpClient);
    }

    /// <summary>
    /// Creates the registration for an OpenAI-compatible Responses provider.
    /// </summary>
    private static AgentProviderRegistration CreateResponsesRegistration(ResponsesProviderDefinition provider, HttpClient httpClient, ILoggerFactory loggerFactory)
    {
        var client = CreateOpenAIClient(provider, httpClient, null, loggerFactory);
        return new(model => CreateStatelessClient(client.GetResponsesClient(), model), httpClient);
    }

    /// <summary>
    /// Creates a registration that shares one authenticated Responses client across the provider's ChatGPT models.
    /// </summary>
    private static AgentProviderRegistration CreateChatGptRegistration(ResponsesProviderDefinition provider, HttpClient httpClient, string providerName,
        Func<string, AuthenticationPolicy>? chatGptPolicyFactory, ILoggerFactory loggerFactory)
    {
        // Defer validation until this provider is selected so a bad endpoint cannot block health checks for other providers.
        var client = new Lazy<ResponsesClient>(() =>
        {
            if (AgentProviderValidation.GetChatGptEndpointError(provider) is { } error)
            {
                throw new InvalidOperationException(error);
            }
            var chatGptPolicy = chatGptPolicyFactory?.Invoke(providerName) ?? throw new InvalidOperationException("Sign in with ChatGPT requires a local session.");
            return CreateOpenAIClient(provider, httpClient, chatGptPolicy, loggerFactory).GetResponsesClient();
        });

        return new(model => new ChatGptChatClient(providerName, model, client.Value), httpClient);
    }

    /// <summary>
    /// Creates the registration for a Microsoft Foundry project provider.
    /// </summary>
    private static AgentProviderRegistration CreateFoundryProjectRegistration(FoundryProjectProviderDefinition provider, HttpClient httpClient, ILoggerFactory loggerFactory)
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
        return new(model => CreateStatelessClient(openAIClient.GetProjectResponsesClientForModel(model), model), httpClient);
    }

    private static CredentialDefinition GetOpenAICredential(IAgentProviderDefinition provider) => provider switch
    {
        ChatProviderDefinition chat => chat.Credential,
        ResponsesProviderDefinition responses => responses.Credential,
        _ => throw new InvalidOperationException($"Provider type '{provider.Type}' does not support OpenAI credentials."),
    };

    /// <summary>
    /// Creates an OpenAI SDK client using the supplied authentication policy or the configured endpoint credentials.
    /// </summary>
    private static OpenAIClient CreateOpenAIClient(IAgentProviderDefinition provider, HttpClient httpClient, AuthenticationPolicy? policy,
        ILoggerFactory loggerFactory)
    {
        var options = new OpenAIClientOptions
        {
            Endpoint = NormalizeEndpoint(provider.BaseUrl, provider.Type),
            ClientLoggingOptions = new() { LoggerFactory = loggerFactory },

            // The factory's HTTP resilience handler owns retries and request timeouts.
            Transport = new HttpClientPipelineTransport(httpClient),
            RetryPolicy = new ClientRetryPolicy(0),
            NetworkTimeout = Timeout.InfiniteTimeSpan,
        };

        // The policy obtains a current token per request, so the shared SDK client can outlive an access token.
        if (policy is not null)
        {
            return new OpenAIClient(policy, options);
        }

        var credential = GetOpenAICredential(provider);
        return string.Equals(credential.Type, "None", StringComparison.OrdinalIgnoreCase)
            ? new OpenAIClient(new AnonymousAuthenticationPolicy(), options)
            : new OpenAIClient(new ApiKeyCredential(credential.ApiKey!), options);
    }

    // The SDK requires an authentication policy even when the endpoint accepts anonymous requests.
    private sealed class AnonymousAuthenticationPolicy : AuthenticationPolicy
    {
        public override void Process(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int index) =>
            ProcessNext(message, pipeline, index);

        public override ValueTask ProcessAsync(PipelineMessage message, IReadOnlyList<PipelinePolicy> pipeline, int index) =>
            ProcessNextAsync(message, pipeline, index);
    }

    /// <summary>
    /// Creates a client that disables provider storage for every inference request, including those in the tool loop.
    /// </summary>
    private static IChatClient CreateStatelessClient(ResponsesClient client, string model) => client.AsIChatClient(model).AsBuilder()
        .ConfigureOptions(options =>
        {
            options.ConversationId = null;
            options.RawRepresentationFactory = static _ => new CreateResponseOptions { StoredOutputEnabled = false };
        })
        .Build();

    #endregion

    #region Provider Utilities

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

    private sealed record AgentProviderRegistration(Func<string, IChatClient> CreateChatClient, HttpClient HttpClient);

    #endregion
}
