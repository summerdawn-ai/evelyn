namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents configuration options for agent endpoints.
/// </summary>
public class AgentOptions
{
    /// <summary>
    /// Gets or sets the base URL of the OpenAI-compatible API endpoint.
    /// </summary>
    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1";

    /// <summary>
    /// Gets or sets the API key.
    /// </summary>
    public string? ApiKey { get; set; }
}
