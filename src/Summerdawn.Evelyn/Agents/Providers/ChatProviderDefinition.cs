using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Configures an OpenAI-compatible Chat Completions endpoint.
/// </summary>
public sealed class ChatProviderDefinition : IAgentProviderDefinition
{
    /// <inheritdoc/>
    public AgentProviderType Type => AgentProviderType.Chat;

    /// <inheritdoc/>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the credential for the provider endpoint.
    /// </summary>
    public CredentialDefinition Credential { get; set; } = new();
}
