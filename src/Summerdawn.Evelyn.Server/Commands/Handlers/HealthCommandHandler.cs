using Microsoft.Extensions.Options;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;
using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Health;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Handles live health checks for configured Evelyn integrations.
/// </summary>
internal sealed class HealthCommandHandler(IServiceProvider services, IOptions<AgentFactoryOptions> agentOptions,
    IOptions<MicrosoftConnectorOptions> microsoftOptions, IOptions<LinkedInConnectorOptions> linkedInOptions,
    ILogger<HealthCommandHandler> logger)
{
    /// <summary>
    /// Checks every configured provider, MCP server, and connector.
    /// </summary>
    internal async Task<int> CheckAllAsync(CancellationToken cancellationToken)
    {
        var settings = agentOptions.Value;
        int exitCode = 0;
        foreach (string providerName in settings.Providers.Keys)
        {
            exitCode |= await CheckAsync($"provider {providerName}", () => CheckProviderCoreAsync(providerName, cancellationToken), cancellationToken);
        }

        foreach (string serverName in settings.McpServers.Keys)
        {
            exitCode |= await CheckAsync($"MCP server {serverName}", () => CheckMcpServerCoreAsync(serverName, cancellationToken), cancellationToken);
        }

        bool hasConfiguredConnector = false;
        if (IsMicrosoftConfigured(microsoftOptions.Value))
        {
            hasConfiguredConnector = true;
            exitCode |= await CheckAsync("connector Microsoft", () => CheckMicrosoftAsync(cancellationToken), cancellationToken);
        }
        else
        {
            logger.LogWarning("Connector {ConnectorName} is not configured.", "Microsoft");
        }

        if (IsLinkedInConfigured(linkedInOptions.Value))
        {
            hasConfiguredConnector = true;
            exitCode |= await CheckAsync("connector LinkedIn", () => CheckLinkedInAsync(cancellationToken), cancellationToken);
        }
        else
        {
            logger.LogWarning("Connector {ConnectorName} is not configured.", "LinkedIn");
        }

        if (!hasConfiguredConnector)
        {
            logger.LogError("No source connectors are configured.");
            exitCode = 1;
        }

        return exitCode;
    }

    /// <summary>
    /// Checks one named provider through every configured agent that uses it.
    /// </summary>
    internal Task<int> CheckProviderAsync(string providerName, CancellationToken cancellationToken) =>
        CheckAsync($"provider {providerName}", () => CheckProviderCoreAsync(providerName, cancellationToken), cancellationToken);

    private async Task CheckProviderCoreAsync(string providerName, CancellationToken cancellationToken)
    {
        var settings = agentOptions.Value;
        if (!settings.Providers.ContainsKey(providerName))
        {
            throw new InvalidOperationException($"The provider '{providerName}' is not configured.");
        }

        var factory = services.GetRequiredService<ChatClientFactory>();
        var agentTypes = settings.Types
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
    internal Task<int> CheckMcpServerAsync(string name, CancellationToken cancellationToken) =>
        CheckAsync($"MCP server {name}", () => CheckMcpServerCoreAsync(name, cancellationToken), cancellationToken);

    private async Task CheckMcpServerCoreAsync(string name, CancellationToken cancellationToken)
    {
        var servers = agentOptions.Value.McpServers;
        if (!servers.TryGetValue(name, out var server))
        {
            throw new InvalidOperationException($"MCP server '{name}' is not configured.");
        }

        var registry = services.GetRequiredService<IMcpToolRegistry>();
        var availableTools = await registry.GetToolNamesAsync(server, cancellationToken);
        var availableToolNames = new HashSet<string>(availableTools, StringComparer.Ordinal);
        foreach (string toolName in server.Tools)
        {
            if (!availableToolNames.Contains(toolName))
            {
                throw new InvalidOperationException($"MCP server '{name}' does not expose configured tool '{toolName}'.");
            }
        }

        logger.LogInformation("MCP server {ServerName} is healthy.", name);
    }

    /// <summary>
    /// Checks one configured agent.
    /// </summary>
    internal Task<int> CheckAgentAsync(AgentType agentType, CancellationToken cancellationToken) =>
        CheckAsync($"agent {agentType}", () => CheckAgentCoreAsync(agentType, cancellationToken), cancellationToken);

    private async Task CheckAgentCoreAsync(AgentType agentType, CancellationToken cancellationToken)
    {
        if (!agentOptions.Value.Types.TryGetValue(agentType, out var typeConfig))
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
    internal Task<int> CheckConnectorAsync(string connectorName, CancellationToken cancellationToken) => connectorName.ToLowerInvariant() switch
    {
        "microsoft" => CheckAsync($"connector {connectorName}", () => CheckMicrosoftAsync(cancellationToken), cancellationToken),
        "linkedin" => CheckAsync($"connector {connectorName}", () => CheckLinkedInAsync(cancellationToken), cancellationToken),
        _ => throw new ArgumentException($"Unsupported connector '{connectorName}'. Supported connectors are Microsoft and LinkedIn.", nameof(connectorName)),
    };

    /// <summary>
    /// Checks the Microsoft connector.
    /// </summary>
    private async Task CheckMicrosoftAsync(CancellationToken cancellationToken)
    {
        var options = microsoftOptions.Value;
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
        var options = linkedInOptions.Value;
        if (string.IsNullOrWhiteSpace(options.AccessToken))
        {
            throw new InvalidOperationException("The LinkedIn connector is missing its access token.");
        }

        await services.GetRequiredService<LinkedInDmaPageClient>().CheckHealthAsync(cancellationToken);
        logger.LogInformation("Connector LinkedIn is healthy.");
    }

    private static bool IsMicrosoftConfigured(MicrosoftConnectorOptions options) =>
        !string.IsNullOrWhiteSpace(options.UserId) && !string.IsNullOrWhiteSpace(options.Credential.CredentialType);

    private static bool IsLinkedInConfigured(LinkedInConnectorOptions options) =>
        !string.IsNullOrWhiteSpace(options.UserId) && !string.IsNullOrWhiteSpace(options.AccessToken);

    /// <summary>
    /// Records a health-check failure while allowing remaining checks to run.
    /// </summary>
    private async Task<int> CheckAsync(string name, Func<Task> check, CancellationToken cancellationToken)
    {
        try
        {
            await check();
            return 0;
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception exception)
        {
            logger.LogError(exception, "Health check for {HealthCheckName} failed. {FailureReason}", name, exception.Message);
            return 1;
        }
    }
}
