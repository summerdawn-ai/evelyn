using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents one external MCP server and the agent types allowed to use its selected tools.
/// </summary>
public sealed class McpServerOptions
{
    /// <summary>
    /// Gets or sets the transport type. Only HTTP is supported.
    /// </summary>
    public McpServerType Type { get; set; } = McpServerType.Http;

    /// <summary>
    /// Gets or sets the complete HTTP or HTTPS MCP endpoint, including any path.
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the exact server-defined tool names to expose.
    /// </summary>
    public string[] Tools { get; set; } = [];

    /// <summary>
    /// Gets or sets the agent types allowed to use the selected tools.
    /// </summary>
    public AgentType[] Agents { get; set; } = [];
}
