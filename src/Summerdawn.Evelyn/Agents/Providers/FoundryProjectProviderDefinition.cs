using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Configures a Microsoft Foundry project endpoint.
/// </summary>
public sealed class FoundryProjectProviderDefinition : IAgentProviderDefinition
{
    /// <inheritdoc/>
    public AgentProviderType Type => AgentProviderType.FoundryProject;

    /// <inheritdoc/>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the credential for the provider endpoint.
    /// </summary>
    public AzureCredentialDefinition Credential { get; set; } = new();

    /// <inheritdoc/>
    public string[] Tools { get; set; } = [];
}
