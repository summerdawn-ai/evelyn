using ModelContextProtocol.Client;


namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Resolves and retains server-defined MCP tools for configured endpoints.
/// </summary>
public interface IMcpToolRegistry
{
    /// <summary>
    /// Discovers and returns one named tool from a configured MCP server.
    /// </summary>
    /// <param name="server">The MCP server configuration.</param>
    /// <param name="toolName">The exact MCP tool name to resolve.</param>
    /// <param name="cancellationToken">Cancels the caller's wait for tool discovery.</param>
    /// <returns>The server-defined tool, ready for agent registration.</returns>
    public Task<McpClientTool> GetToolAsync(McpServerDefinition server, string toolName, CancellationToken cancellationToken = default);

    /// <summary>
    /// Discovers the names of all tools exposed by a configured MCP server without invoking them.
    /// </summary>
    /// <param name="server">The MCP server configuration.</param>
    /// <param name="cancellationToken">Cancels the caller's wait for tool discovery.</param>
    /// <returns>The exact server-defined tool names.</returns>
    public Task<IReadOnlyCollection<string>> GetToolNamesAsync(McpServerDefinition server, CancellationToken cancellationToken = default);
}
