namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Specifies the transport used to connect to an external MCP server.
/// </summary>
public enum McpServerType
{
    /// <summary>
    /// Indicates an HTTP-based MCP transport.
    /// </summary>
    Http,

    /// <summary>
    /// Indicates a standard input/output MCP transport launched as a child process.
    /// </summary>
    Stdio
}
