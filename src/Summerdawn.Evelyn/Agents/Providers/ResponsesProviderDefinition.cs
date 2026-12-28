using System.Text.Json.Serialization;

using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Agents;

/// <summary>
/// Represents the configuration of an OpenAI-compatible Responses endpoint.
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

    /// <summary>
    /// Gets whether the provider uses Sign in with ChatGPT.
    /// </summary>
    [JsonIgnore]
    public bool UsesChatGpt => string.Equals(Credential.Type, "ChatGptLoginCredential", StringComparison.OrdinalIgnoreCase);

    /// <inheritdoc/>
    public string[] Tools { get; set; } = [];
}
