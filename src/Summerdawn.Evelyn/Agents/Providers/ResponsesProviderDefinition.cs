using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Configures an OpenAI-compatible Responses endpoint.
/// </summary>
public sealed class ResponsesProviderDefinition : IAgentProviderDefinition
{
    /// <inheritdoc/>
    public AgentProviderType Type => AgentProviderType.Responses;

    /// <inheritdoc/>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the credential for the provider endpoint.
    /// </summary>
    public CredentialDefinition Credential { get; set; } = new();

    /// <inheritdoc/>
    public string[] Tools { get; set; } = [];
}
