namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Represents one external MCP server and its selected tools.
/// </summary>
public sealed class McpServerDefinition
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
}
