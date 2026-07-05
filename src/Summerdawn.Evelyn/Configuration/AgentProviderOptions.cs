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
    /// Gets or sets the API key.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;
}
