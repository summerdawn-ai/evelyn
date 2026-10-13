using System.CommandLine.Parsing;

using DotMake.CommandLine;

using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Configuration;

using static Summerdawn.Evelyn.Server.CommandValidator;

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
        /// Gets or sets the transport type.
        /// </summary>
        [CliOption(Required = true, Description = "Transport type", AllowedValues = ["Http", "Stdio"])]
        public McpServerType Type { get; set; }

        /// <summary>
        /// Gets or sets the HTTP or HTTPS MCP endpoint URL.
        /// </summary>
        [CliOption(Required = false, Description = "Complete HTTP or HTTPS MCP endpoint, including any path",
            ValidationPattern = @"(?i)^https?://[^/?#\s]+(?:[/?#]\S*)?$", ValidationMessage = "Specify an absolute HTTP or HTTPS URL.")]
        public string? Url { get; set; }

        /// <summary>
        /// Gets or sets the executable used to launch a stdio MCP server.
        /// </summary>
        [CliOption(Required = false, Description = "Executable used to launch a stdio MCP server")]
        public string? Command { get; set; }

        /// <summary>
        /// Gets or sets the arguments passed to a stdio MCP server.
        /// </summary>
        [CliOption(Required = false, Description = "Arguments passed to the stdio MCP server", AllowMultipleArgumentsPerToken = true,
            Arity = CliArgumentArity.OneOrMore)]
        public string[] Args { get; set; } = [];

        /// <summary>
        /// Gets or sets explicit stdio server environment variables as KEY=VALUE entries.
        /// </summary>
        [CliOption(Required = false, Description = "Explicit stdio server environment variables as KEY=VALUE entries",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[] Env { get; set; } = [];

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

        public Task<int> RunAsync(CliContext context) => ValidateAndRun(context, Validate, RunAfterValidateAsync);

        private async Task<int> RunAfterValidateAsync(CliContext context)
        {
            await RunAsync(context,
                (handler, path, token) => handler.AddMcpServerAsync(path, Name, Type, Url, Command, Args, Env, Tools, Agents, token));
            return 0;
        }

        private static void Validate(CommandResult result) =>
            ValidateTransport(result, result.GetValue<McpServerType?>("--type") ?? McpServerType.Http);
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
        /// Gets or sets the replacement transport type.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement transport type", AllowedValues = ["Http", "Stdio"])]
        public McpServerType? Type { get; set; }

        /// <summary>
        /// Gets or sets the HTTP or HTTPS MCP endpoint URL.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement HTTP or HTTPS MCP endpoint",
            ValidationPattern = @"(?i)^https?://[^/?#\s]+(?:[/?#]\S*)?$", ValidationMessage = "Specify an absolute HTTP or HTTPS URL.")]
        public string? Url { get; set; }

        /// <summary>
        /// Gets or sets the replacement executable for a stdio MCP server.
        /// </summary>
        [CliOption(Required = false, Description = "Replacement executable for a stdio MCP server")]
        public string? Command { get; set; }

        /// <summary>
        /// Gets or sets the replacement arguments for a stdio MCP server.
        /// </summary>
        [CliOption(Required = false, Description = "Replace the stdio server arguments", AllowMultipleArgumentsPerToken = true,
            Arity = CliArgumentArity.OneOrMore)]
        public string[]? Args { get; set; }

        /// <summary>
        /// Gets or sets replacement stdio server environment variables as KEY=VALUE entries.
        /// </summary>
        [CliOption(Required = false, Description = "Replace stdio server environment variables as KEY=VALUE entries",
            AllowMultipleArgumentsPerToken = true, Arity = CliArgumentArity.OneOrMore)]
        public string[]? Env { get; set; }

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

        public Task<int> RunAsync(CliContext context) => ValidateAndRun(context, Validate, RunAfterValidateAsync);

        private async Task<int> RunAfterValidateAsync(CliContext context)
        {
            await RunAsync(context,
                (handler, path, token) => handler.UpdateMcpServerAsync(path, Name, Type, Url, Command, Args, Env, Tools, Agents, token));
            return 0;
        }

        private static void Validate(CommandResult result)
        {
            if (result.GetValue<McpServerType?>("--type") is { } type)
            {
                ValidateTransport(result, type);
            }
        }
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

    private static void ValidateTransport(CommandResult result, McpServerType type)
    {
        string? url = result.GetValue<string?>("--url");
        string? command = result.GetValue<string?>("--command");
        bool hasArgs = result.GetValue<string[]>("--args") is { Length: > 0 };
        bool hasEnv = result.GetValue<string[]>("--env") is { Length: > 0 };

        if (type == McpServerType.Http)
        {
            if (string.IsNullOrWhiteSpace(url))
            {
                result.AddError("Specify --url when --type is Http.");
            }

            if (command is not null || hasArgs || hasEnv)
            {
                result.AddError("--command, --args, and --env can only be used when --type is Stdio.");
            }
        }
        else if (type == McpServerType.Stdio)
        {
            if (string.IsNullOrWhiteSpace(command))
            {
                result.AddError("Specify --command when --type is Stdio.");
            }

            if (url is not null)
            {
                result.AddError("--url can only be used when --type is Http.");
            }
        }
    }
}
