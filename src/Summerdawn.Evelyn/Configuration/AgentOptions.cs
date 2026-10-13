using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents runtime configuration options for agents, providers, and external MCP servers.
/// </summary>
public class AgentOptions
{
    /// <summary>
    /// Gets or sets the runtime provider/model selection for each configured agent type.
    /// </summary>
    public Dictionary<AgentType, AgentTypeConfig> Types { get; set; } = [];

    /// <summary>
    /// Gets or sets the named provider endpoint configurations.
    /// </summary>
    public Dictionary<string, AgentProviderOptions> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the named external MCP server configurations.
    /// </summary>
    public Dictionary<string, McpServerOptions> McpServers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
