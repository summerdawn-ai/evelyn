using ModelContextProtocol.Client;

using Summerdawn.Evelyn.Configuration;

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
    public Task<McpClientTool> GetToolAsync(McpServerOptions server, string toolName, CancellationToken cancellationToken = default);
}
