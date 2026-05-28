namespace Summerdawn.Evelyn.Services.Configuration;

/// <summary>
/// Represents top-level configuration options for Evelyn services.
/// </summary>
public class EvelynOptions
{
    /// <summary>
    /// Gets or sets the path to the enriched SQLite database file.
    /// Defaults to <c>%LOCALAPPDATA%\Summerdawn.ai\Evelyn\evelyn.enriched.db</c>.
    /// </summary>
    public string DatabasePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Summerdawn.ai", "Evelyn", "evelyn.enriched.db");

    /// <summary>
    /// Gets or sets the agent configuration.
    /// </summary>
    public AgentOptions Agent { get; set; } = new();
}

/// <summary>
/// Represents configuration options for the LLM agent.
/// </summary>
public class AgentOptions
{
    /// <summary>
    /// Gets or sets the base URL of the OpenAI-compatible API endpoint.
    /// Defaults to the OpenRouter API.
    /// </summary>
    public string BaseUrl { get; set; } = "https://openrouter.ai/api/v1";

    /// <summary>
    /// Gets or sets the model identifier to use for chat completions.
    /// </summary>
    public string Model { get; set; } = "openai/gpt-4.1-mini";

    /// <summary>
    /// Gets or sets the API key directly. When set, takes precedence over <see cref="ApiKeyEnvironmentVariable"/>.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the name of the environment variable from which to read the API key
    /// when <see cref="ApiKey"/> is not set directly.
    /// </summary>
    public string ApiKeyEnvironmentVariable { get; set; } = "OPENROUTER_API_KEY";

    /// <summary>
    /// Resolves the effective API key from <see cref="ApiKey"/> or the environment variable.
    /// </summary>
    public string ResolveApiKey()
    {
        if (!string.IsNullOrWhiteSpace(ApiKey))
        {
            return ApiKey;
        }

        string? fromEnv = Environment.GetEnvironmentVariable(ApiKeyEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(fromEnv))
        {
            return fromEnv;
        }

        throw new InvalidOperationException(
            $"No API key found. Set 'Evelyn:Agent:ApiKey' in configuration or the '{ApiKeyEnvironmentVariable}' environment variable.");
    }
}
