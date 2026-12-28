using Microsoft.Extensions.AI;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.DependencyInjection;

namespace Summerdawn.Evelyn.AgentEvaluator;

/// <summary>
/// Selects only the requested providers. No installed connector, MCP, user or database settings enter the fixture.
/// </summary>
internal sealed class ModelClients : IDisposable
{
    private readonly ServiceProvider services;
    private readonly AgentProviderRegistry registry;

    public int Attempts { get; private set; }

    public ModelClients(IConfiguration config, IEnumerable<string> providers)
    {
        var selected = new Dictionary<string, IAgentProviderDefinition>(StringComparer.OrdinalIgnoreCase);
        foreach (string key in providers.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            var section = config.GetSection($"Evelyn:Agents:Providers:{key}");
            selected[key] = section.Exists() ? section.GetAgentProviderDefinition()
                : throw new InvalidDataException($"Provider '{key}' is missing from the selected settings.");
        }

        var collection = new ServiceCollection();
        foreach (string key in selected.Keys)
        {
            // One sequential execution per client registry. Count attempts inside the production retry policy.
            var http = collection.AddHttpClient($"agents-{key}", client => client.Timeout = Timeout.InfiniteTimeSpan);
            http.AddResilienceHandler("provider", ServiceCollectionExtensions.ConfigureProviderResilienceHandler);
            http.AddHttpMessageHandler(() => new AttemptHandler(this));
        }
        services = collection.BuildServiceProvider();
        registry = new AgentProviderRegistry(selected, services.GetRequiredService<IHttpClientFactory>(), null, NullLoggerFactory.Instance);
    }

    /// <summary>
    /// Resolves the model once at preparation time, independently of the credentials used later to execute the file.
    /// </summary>
    public static AgentTypeDefinition Defaults(IConfiguration settings, AgentType type, string? provider, string? model)
    {
        var role = settings.GetSection($"Evelyn:Agents:Types:{type}").Get<AgentTypeDefinition>() ?? new();
        string[] providers = settings.GetSection("Evelyn:Agents:Providers").GetChildren().Select(p => p.Key).ToArray();
        if (provider is null && role.Provider == "Default" && providers.Length == 1 && !providers.Contains("Default", StringComparer.OrdinalIgnoreCase))
        {
            provider = providers[0];
            Console.Error.WriteLine($"Provider 'Default' is missing. Using the only configured provider '{provider}'.");
        }

        role.Provider = provider ?? role.Provider;
        role.Model = model ?? role.Model;
        ArgumentException.ThrowIfNullOrWhiteSpace(role.Provider);
        ArgumentException.ThrowIfNullOrWhiteSpace(role.Model);
        return role;
    }

    public IChatClient Create(string provider, string model) => registry.CreateChatClient(provider, model);

    private sealed class AttemptHandler(ModelClients owner) : DelegatingHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            owner.Attempts++;
            return base.SendAsync(request, cancellationToken);
        }
    }

    public void Dispose()
    {
        registry.Dispose();
        services.Dispose();
    }
}
