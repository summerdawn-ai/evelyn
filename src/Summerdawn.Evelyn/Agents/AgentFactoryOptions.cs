using Summerdawn.Evelyn.Agents.Tools;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Represents options for creating agents with configured providers, models, and external MCP tools.
/// </summary>
public class AgentFactoryOptions
{
    /// <summary>
    /// Gets or sets the runtime provider/model selection for each configured agent type.
    /// </summary>
    public Dictionary<AgentType, AgentTypeDefinition> Types { get; set; } = [];

    /// <summary>
    /// Gets or sets the named provider endpoint definitions.
    /// </summary>
    public Dictionary<string, IAgentProviderDefinition> Providers { get; set; } = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Gets or sets the named external MCP server definitions.
    /// </summary>
    public Dictionary<string, McpServerDefinition> McpServers { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}
