using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents one external MCP server and the agent types allowed to use its selected tools.
/// </summary>
public sealed class McpServerOptions
{
    /// <summary>
    /// Gets or sets the transport type.
    /// </summary>
    public McpServerType Type { get; set; } = McpServerType.Http;

    /// <summary>
    /// Gets or sets the complete HTTP or HTTPS MCP endpoint, including any path.
    /// </summary>
    public string? Url { get; set; }

    /// <summary>
    /// Gets or sets the executable used to launch a stdio MCP server.
    /// </summary>
    public string? Command { get; set; }

    /// <summary>
    /// Gets or sets the arguments passed to a stdio MCP server.
    /// </summary>
    public string[] Args { get; set; } = [];

    /// <summary>
    /// Gets or sets explicit environment variables for a stdio MCP server.
    /// </summary>
    public Dictionary<string, string?> Env { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the exact server-defined tool names to expose.
    /// </summary>
    public string[] Tools { get; set; } = [];

    /// <summary>
    /// Gets or sets the agent types allowed to use the selected tools.
    /// </summary>
    public AgentType[] Agents { get; set; } = [];
}
