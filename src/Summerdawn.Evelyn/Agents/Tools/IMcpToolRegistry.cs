using ModelContextProtocol.Client;

namespace Summerdawn.Evelyn.Agents.Tools;

/// <summary>
/// Resolves and retains server-defined MCP tools for configured endpoints.
/// </summary>
public interface IMcpToolRegistry
{
    /// <summary>
    /// Discovers and returns one named tool from an HTTP MCP endpoint.
    /// </summary>
    /// <param name="baseUrl">The MCP server endpoint.</param>
    /// <param name="toolName">The exact MCP tool name to resolve.</param>
    /// <param name="cancellationToken">Cancels the caller's wait for tool discovery.</param>
    /// <returns>The server-defined tool, ready for agent registration.</returns>
    public Task<McpClientTool> GetToolAsync(string baseUrl, string toolName, CancellationToken cancellationToken = default);
}
