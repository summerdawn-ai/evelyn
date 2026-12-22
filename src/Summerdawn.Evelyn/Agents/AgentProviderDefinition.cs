using Summerdawn.Evelyn.Security;
namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Represents the endpoint and authentication definition for one named agent provider.
/// </summary>
public sealed class AgentProviderDefinition
{
    /// <summary>
    /// Gets or sets the endpoint protocol to use for this provider.
    /// </summary>
    public AgentProviderType Type { get; set; }

    /// <summary>
    /// Gets or sets the base URL of the provider endpoint.
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the credential for the provider endpoint.
    /// </summary>
    public CredentialDefinition Credential { get; set; } = new();

    /// <summary>
    /// Gets or sets the provider-hosted tool names available to agent types that allow them.
    /// </summary>
    public string[] Tools { get; set; } = [];

}
