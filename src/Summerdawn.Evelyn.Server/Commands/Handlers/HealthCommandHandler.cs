using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Configuration;
using Summerdawn.Evelyn.Health;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Handles live health checks for configured Evelyn integrations.
/// </summary>
internal sealed class HealthCommandHandler(IServiceProvider services, IConfiguration configuration, ILogger<HealthCommandHandler> logger)
{
    /// <summary>
    /// Checks every configured provider, MCP server, and connector.
    /// </summary>
    internal async Task CheckAllAsync(CancellationToken cancellationToken)
    {
        foreach (var provider in configuration.GetSection("Evelyn:Agents:Providers").GetChildren())
        {
            await CheckAsync($"provider {provider.Key}", () => CheckProviderCoreAsync(provider.Key, cancellationToken), cancellationToken);
        }

        foreach (var server in configuration.GetSection("Evelyn:Agents:McpServers").GetChildren())
        {
            await CheckAsync($"MCP server {server.Key}", () => CheckMcpServerAsync(server.Key, cancellationToken), cancellationToken);
        }

        await CheckConfiguredConnectorAsync("Microsoft", cancellationToken);
        await CheckConfiguredConnectorAsync("LinkedIn", cancellationToken);
    }

    /// <summary>
    /// Checks one named provider through every configured agent that uses it.
    /// </summary>
    internal Task CheckProviderAsync(string providerName, CancellationToken cancellationToken) =>
        CheckAsync($"provider {providerName}", () => CheckProviderCoreAsync(providerName, cancellationToken), cancellationToken);

    private async Task CheckProviderCoreAsync(string providerName, CancellationToken cancellationToken)
    {
        if (!configuration.GetSection($"Evelyn:Agents:Providers:{providerName}").Exists())
        {
            throw new InvalidOperationException($"The provider '{providerName}' is not configured.");
        }

        var factory = services.GetRequiredService<ChatClientFactory>();
        var agentOptions = configuration.GetSection("Evelyn:Agents").Get<AgentOptions>()
            ?? throw new InvalidOperationException("Agent configuration is missing.");
        var agentTypes = agentOptions.Types
            .Where(pair => string.Equals(pair.Value.Provider, providerName, StringComparison.OrdinalIgnoreCase))
            .ToArray();
        if (agentTypes.Length == 0)
        {
            throw new InvalidOperationException($"Provider '{providerName}' is not assigned to an agent, so its health cannot be checked.");
        }

        foreach (var agentType in agentTypes)
        {
            await factory.CreateChatClient(agentType.Key, agentType.Value.Model).CheckHealthAsync(cancellationToken);
        }

        logger.LogInformation("Provider {ProviderName} is healthy.", providerName);
    }

    /// <summary>
    /// Verifies fresh MCP discovery without invoking external information-gathering tools.
    /// </summary>
    internal async Task CheckMcpServerAsync(string name, CancellationToken cancellationToken)
    {
        var server = configuration.GetSection($"Evelyn:Agents:McpServers:{name}").Get<McpServerOptions>()
            ?? throw new InvalidOperationException($"MCP server '{name}' is not configured.");
        await using var registry = new McpToolRegistry(services.GetRequiredService<IHttpClientFactory>(),
            services.GetRequiredService<ILogger<McpToolRegistry>>());
        foreach (string toolName in server.Tools)
        {
            await registry.GetToolAsync(server.BaseUrl, toolName, cancellationToken);
        }

        logger.LogInformation("MCP server {ServerName} is healthy.", name);
    }

    /// <summary>
    /// Checks one configured agent.
    /// </summary>
    internal Task CheckAgentAsync(AgentType agentType, CancellationToken cancellationToken) =>
        CheckAsync($"agent {agentType}", () => CheckAgentCoreAsync(agentType, cancellationToken), cancellationToken);

    private async Task CheckAgentCoreAsync(AgentType agentType, CancellationToken cancellationToken)
    {
        var agentOptions = configuration.GetSection("Evelyn:Agents").Get<AgentOptions>()
            ?? throw new InvalidOperationException("Agent configuration is missing.");
        if (!agentOptions.Types.TryGetValue(agentType, out var typeConfig))
        {
            throw new ArgumentException($"No agent type defined for key '{agentType}'.", nameof(agentType));
        }

        var factory = services.GetRequiredService<ChatClientFactory>();
        await factory.CreateChatClient(agentType, typeConfig.Model).CheckHealthAsync(cancellationToken);
        logger.LogInformation("Agent {AgentType} is healthy.", agentType);
    }

    /// <summary>
    /// Checks one connector identified by its command-line name.
    /// </summary>
    internal Task CheckConnectorAsync(string connectorName, CancellationToken cancellationToken) => connectorName.ToLowerInvariant() switch
    {
        "microsoft" => CheckAsync($"connector {connectorName}", () => CheckMicrosoftAsync(cancellationToken), cancellationToken),
        "linkedin" => CheckAsync($"connector {connectorName}", () => CheckLinkedInAsync(cancellationToken), cancellationToken),
        _ => throw new ArgumentException($"Unsupported connector '{connectorName}'. Supported connectors are Microsoft and LinkedIn.", nameof(connectorName)),
    };

    /// <summary>
    /// Checks a connector when it is configured.
    /// </summary>
    private async Task CheckConfiguredConnectorAsync(string connectorName, CancellationToken cancellationToken)
    {
        var connector = configuration.GetSection($"Evelyn:Connectors:{connectorName}");
        if (!connector.Exists()
            || (connectorName == "Microsoft" && string.IsNullOrWhiteSpace(connector["UserId"])))
        {
            logger.LogInformation("Connector {ConnectorName} is not configured.", connectorName);
            return;
        }

        await CheckAsync($"connector {connectorName}", () => CheckConnectorCoreAsync(connectorName, cancellationToken), cancellationToken);
    }

    private Task CheckConnectorCoreAsync(string connectorName, CancellationToken cancellationToken) => connectorName.ToLowerInvariant() switch
    {
        "microsoft" => CheckMicrosoftAsync(cancellationToken),
        "linkedin" => CheckLinkedInAsync(cancellationToken),
        _ => throw new ArgumentException($"Unsupported connector '{connectorName}'. Supported connectors are Microsoft and LinkedIn.", nameof(connectorName)),
    };

    /// <summary>
    /// Checks the Microsoft connector.
    /// </summary>
    private async Task CheckMicrosoftAsync(CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<IOptions<MicrosoftConnectorOptions>>().Value;
        if (string.IsNullOrWhiteSpace(options.UserId))
        {
            throw new InvalidOperationException("The Microsoft connector is missing its user ID.");
        }

        await services.GetRequiredService<MicrosoftGraphPageClient>().CheckHealthAsync(options.UserId, cancellationToken);
        logger.LogInformation("Connector Microsoft is healthy.");
    }

    /// <summary>
    /// Checks the LinkedIn connector.
    /// </summary>
    private async Task CheckLinkedInAsync(CancellationToken cancellationToken)
    {
        var options = services.GetRequiredService<IOptions<LinkedInConnectorOptions>>().Value;
        if (string.IsNullOrWhiteSpace(options.AccessToken))
        {
            throw new InvalidOperationException("The LinkedIn connector is missing its access token.");
        }

        await services.GetRequiredService<LinkedInDmaPageClient>().CheckHealthAsync(cancellationToken);
        logger.LogInformation("Connector LinkedIn is healthy.");
    }

    /// <summary>
    /// Records a health-check failure while allowing remaining checks to run.
    /// </summary>
    private async Task CheckAsync(string name, Func<Task> check, CancellationToken cancellationToken)
    {
        try
        {
            await check();
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError("Health check for {HealthCheckName} failed: {FailureReason}", name, exception.Message);
        }
    }
}
