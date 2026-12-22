namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Describes a named model endpoint with provider-specific credentials.
/// </summary>
public interface IAgentProviderDefinition
{
    /// <summary>
    /// Gets the endpoint protocol.
    /// </summary>
    public AgentProviderType Type { get; }

    /// <summary>
    /// Gets the base URL of the provider endpoint.
    /// </summary>
    public string BaseUrl { get; }

    /// <summary>
    /// Gets the hosted tools, empty for providers without hosted tool support.
    /// </summary>
    public string[] Tools => [];
}
