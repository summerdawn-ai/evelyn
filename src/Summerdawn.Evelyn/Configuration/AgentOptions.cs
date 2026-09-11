using Summerdawn.Evelyn.Agents;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents runtime configuration options for agent types and providers.
/// </summary>
public class AgentOptions
{
    /// <summary>
    /// Gets or sets the runtime provider/model selection for each configured agent type.
    /// </summary>
    public IDictionary<AgentType, AgentTypeConfig> Types { get; set; } = new Dictionary<AgentType, AgentTypeConfig>();

    /// <summary>
    /// Gets or sets the named provider endpoint configurations.
    /// </summary>
    public IDictionary<string, AgentProviderOptions> Providers { get; set; } = new Dictionary<string, AgentProviderOptions>(StringComparer.OrdinalIgnoreCase);
}
