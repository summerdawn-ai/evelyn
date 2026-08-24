namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents one named agent provider configuration.
/// </summary>
public class AgentProviderOptions
{
    /// <summary>
    /// Specifies the endpoint protocol to use for this provider.
    /// </summary>
    public AgentProviderType Type { get; set; }

    /// <summary>
    /// Gets or sets the base URL of the provider endpoint.
    /// </summary>
    public string BaseUrl { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the API key for chat and Responses providers.
    /// </summary>
    /// <remarks>
    /// Foundry project providers authenticate with the credential configured in their <c>Credential</c> subsection and do not use this value.
    /// </remarks>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the Azure credential configuration for Foundry project providers.
    /// </summary>
    public AzureCredentialOptions Credential { get; set; } = new();

    /// <summary>
    /// Gets or sets the maximum number of concurrent agent sessions for this provider.
    /// </summary>
    /// <remarks>
    /// When unset, calls to the provider are not concurrency limited. Waiting for an available
    /// session does not time out and is instead controlled by the caller's cancellation token.
    /// </remarks>
    public int? MaxConcurrentSessions { get; set; }
}
