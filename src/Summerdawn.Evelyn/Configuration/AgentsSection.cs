using Summerdawn.Evelyn.Agents;
using Summerdawn.Evelyn.Agents.Tools;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the agents configuration section.
/// </summary>
public sealed class AgentsSection
{
    /// <summary>
    /// Gets or sets the provider and model selection for each agent type.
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
