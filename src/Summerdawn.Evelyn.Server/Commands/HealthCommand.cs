using DotMake.CommandLine;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Server.DependencyInjection;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Checks the health of configured Evelyn integrations.
/// </summary>
[CliCommand(Name = "health", Description = "Check the health of configured Evelyn integrations",
    Children = [typeof(ProviderCommand), typeof(ConnectorCommand), typeof(AgentCommand), typeof(McpCommand)])]
internal sealed class HealthCommand : ServerCommandBase
{
    /// <summary>
    /// Checks all configured integrations.
    /// </summary>
    public async Task<int> RunAsync(CliContext context)
    {
        await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
        return await provider.GetRequiredService<HealthCommandHandler>().CheckAllAsync(context.CancellationToken);
    }

    /// <summary>
    /// Checks one configured agent provider.
    /// </summary>
    [CliCommand(Name = "provider", Description = "Check one configured agent provider")]
    internal sealed class ProviderCommand : CommandBase
    {
        /// <summary>
        /// Gets or sets the configured provider to check.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured provider name")]
        public string ProviderName { get; set; } = string.Empty;

        public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, cancellationToken) => handler.CheckProviderAsync(ProviderName, cancellationToken));
    }

    /// <summary>
    /// Checks one configured connector.
    /// </summary>
    [CliCommand(Name = "connector", Description = "Check one configured connector")]
    internal sealed class ConnectorCommand : CommandBase
    {
        /// <summary>
        /// Gets or sets the connector to check.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured connector name", AllowedValues = ["Microsoft", "LinkedIn"])]
        public string ConnectorName { get; set; } = string.Empty;

        public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, cancellationToken) => handler.CheckConnectorAsync(ConnectorName, cancellationToken));
    }

    /// <summary>
    /// Checks one configured agent.
    /// </summary>
    [CliCommand(Name = "agent", Description = "Check one configured agent")]
    internal sealed class AgentCommand : CommandBase
    {
        /// <summary>
        /// Gets or sets the agent type to check.
        /// </summary>
        [CliArgument(Required = true, Description = "Agent type", AllowedValues = ["Pipeline", "Assistant", "Federation"])]
        public AgentType AgentType { get; set; }

        public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, cancellationToken) => handler.CheckAgentAsync(AgentType, cancellationToken));
    }

    /// <summary>
    /// Checks one configured MCP server.
    /// </summary>
    [CliCommand(Name = "mcp", Description = "Check MCP connection and selected tool discovery without invoking tools")]
    internal sealed class McpCommand : CommandBase
    {
        /// <summary>
        /// Gets or sets the configured MCP server name.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured MCP server name")]
        public string Name { get; set; } = string.Empty;

        public Task<int> RunAsync(CliContext context) => RunAsync(context, (handler, token) => handler.CheckMcpServerAsync(Name, token));
    }

    /// <summary>
    /// Provides service-provider creation for health commands.
    /// </summary>
    internal abstract class CommandBase : ServerCommandBase
    {
        /// <summary>
        /// Builds command services and executes one health action.
        /// </summary>
        protected async Task<int> RunAsync(CliContext context, Func<HealthCommandHandler, CancellationToken, Task<int>> action)
        {
            await using var provider = ServiceProviderFactory.Build(Settings, NoDefaultSettings, Verbose);
            return await action(provider.GetRequiredService<HealthCommandHandler>(), context.CancellationToken);
        }
    }
}
