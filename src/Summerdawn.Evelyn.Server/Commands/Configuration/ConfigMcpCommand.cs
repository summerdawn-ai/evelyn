using DotMake.CommandLine;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;

namespace Summerdawn.Evelyn.Server.Commands;

/// <summary>
/// Manages named external MCP servers for information gathering.
/// </summary>
[CliCommand(Name = "mcp", Description = "Manage external MCP servers",
    Children = [typeof(ListCommand), typeof(ShowCommand), typeof(AddCommand), typeof(UpdateCommand), typeof(RemoveCommand)])]
internal sealed class ConfigMcpCommand
{
    public void Run(CliContext context) => context.ShowHelp();

    [CliCommand(Name = "list", Description = "List configured MCP servers")]
    internal sealed class ListCommand : ConfigCommandBase
    {
        public Task RunAsync(CliContext context) => RunAsync(context, static (handler, path, token) => handler.ListMcpServersAsync(path, token));
    }

    [CliCommand(Name = "show", Description = "Show one configured MCP server")]
    internal sealed class ShowCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the configured MCP server name.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured MCP server name")]
        public string Name { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, token) => handler.ShowMcpServerAsync(path, Name, token));
    }

    [CliCommand(Name = "add", Description = "Add one MCP server")]
    internal sealed class AddCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the configured MCP server name.
        /// </summary>
        [CliArgument(Required = true, Description = "Name to assign to the MCP server")]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the HTTP transport type.
        /// </summary>
        [CliOption(Required = false, Description = "Transport type; HTTPS endpoints are supported", AllowedValues = ["Http"])]
        public McpServerType Type { get; set; } = McpServerType.Http;

        /// <summary>
        /// Gets or sets the complete MCP endpoint URL.
        /// </summary>
        [CliOption(Required = true, Description = "Complete MCP endpoint, including any path",
            ValidationPattern = @"(?i)^https?://[^/?#\s]+(?:[/?#]\S*)?$", ValidationMessage = "Specify an absolute HTTP or HTTPS URL.")]
        public string BaseUrl { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the selected server-defined tool names.
        /// </summary>
        [CliOption(Required = true, Description = "Exact server-defined tool names to expose", AllowMultipleArgumentsPerToken = true)]
        public string[] Tools { get; set; } = [];

        /// <summary>
        /// Gets or sets the agent types allowed to use the selected tools.
        /// </summary>
        [CliOption(Required = true, Description = "Agent types permitted to use the selected tools", AllowedValues = ["Pipeline", "Interactive"],
            AllowMultipleArgumentsPerToken = true)]
        public AgentType[] Agents { get; set; } = [];

        public Task RunAsync(CliContext context) => RunAsync(context,
            (handler, path, token) => handler.AddMcpServerAsync(path, Name, Type, BaseUrl, Tools, Agents, token));
    }

    [CliCommand(Name = "update", Description = "Update one MCP server")]
    internal sealed class UpdateCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the configured MCP server name.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured MCP server name")]
        public string Name { get; set; } = string.Empty;

        /// <summary>
        /// Gets or sets the HTTP transport type.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement transport type", AllowedValues = ["Http"])]
        public McpServerType? Type { get; set; }

        /// <summary>
        /// Gets or sets the complete MCP endpoint URL.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement MCP endpoint",
            ValidationPattern = @"(?i)^https?://[^/?#\s]+(?:[/?#]\S*)?$", ValidationMessage = "Specify an absolute HTTP or HTTPS URL.")]
        public string? BaseUrl { get; set; }

        /// <summary>
        /// Gets or sets the selected server-defined tool names.
        /// </summary>
        [CliOption(Required = false, Description = "Replace the selected tool names", AllowMultipleArgumentsPerToken = true)]
        public string[]? Tools { get; set; }

        /// <summary>
        /// Gets or sets the agent types allowed to use the selected tools.
        /// </summary>
        [CliOption(Required = false, Description = "Replace the agent types permitted to use the selected tools", AllowedValues = ["Pipeline", "Interactive"],
            AllowMultipleArgumentsPerToken = true)]
        public AgentType[]? Agents { get; set; }

        public Task RunAsync(CliContext context) => RunAsync(context,
            (handler, path, token) => handler.UpdateMcpServerAsync(path, Name, Type, BaseUrl, Tools, Agents, token));
    }

    [CliCommand(Name = "remove", Description = "Remove one MCP server configuration")]
    internal sealed class RemoveCommand : ConfigCommandBase
    {
        /// <summary>
        /// Gets or sets the configured MCP server name.
        /// </summary>
        [CliArgument(Required = true, Description = "Configured MCP server name")]
        public string Name { get; set; } = string.Empty;

        public Task RunAsync(CliContext context) => RunAsync(context, (handler, path, token) => handler.RemoveMcpServerAsync(path, Name, token));
    }
}
