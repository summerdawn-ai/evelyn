namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents top-level configuration options for Evelyn services.
/// </summary>
public class EvelynOptions
{
    /// <summary>
    /// Gets or sets the path to the host SQLite database file used for raw snapshot loading.
    /// Defaults to <c>%LOCALAPPDATA%\Summerdawn.ai\Evelyn\clean.db</c>.
    /// </summary>
    public string DatabasePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Summerdawn.ai", "Evelyn", "clean.db");

    /// <summary>
    /// Gets or sets the path to the derived SQLite database file.
    /// Defaults to <c>%LOCALAPPDATA%\Summerdawn.ai\Evelyn\derived.db</c>.
    /// </summary>
    public string DerivedDatabasePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Summerdawn.ai", "Evelyn", "derived.db");

    /// <summary>
    /// Gets or sets the path to the shared SQLite database file.
    /// Defaults to <c>%LOCALAPPDATA%\Summerdawn.ai\Evelyn\shared.db</c>.
    /// </summary>
    public string SharedDatabasePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Summerdawn.ai", "Evelyn", "shared.db");

    /// <summary>
    /// Gets or sets the agent configuration.
    /// </summary>
    public AgentOptions Agent { get; set; } = new();

    /// <summary>
    /// Gets or sets the enrichment configuration.
    /// </summary>
    public EnrichmentOptions Enrichment { get; set; } = new();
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

/// <summary>
/// Represents configuration options for enrichment workflows.
/// </summary>
public class EnrichmentOptions
{
    /// <summary>
    /// Gets or sets the path to the raw SQLite database file.
    /// Defaults to <c>%LOCALAPPDATA%\Summerdawn.ai\Evelyn\raw.db</c>.
    /// </summary>
    public string RawDatabasePath { get; set; } = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Summerdawn.ai", "Evelyn", "raw.db");

    /// <summary>
    /// Gets or sets the public LinkedIn profile enrichment configuration.
    /// </summary>
    public LinkedInProfileOptions LinkedInProfiles { get; set; } = new();
}

/// <summary>
/// Represents configuration options for public LinkedIn profile enrichment.
/// </summary>
public class LinkedInProfileOptions
{
    /// <summary>
    /// Gets or sets the LinkdAPI base URL.
    /// </summary>
    public string BaseUrl { get; set; } = "https://linkdapi.com/api/v1";

    /// <summary>
    /// Gets or sets the API key directly. When set, takes precedence over <see cref="ApiKeyEnvironmentVariable"/>.
    /// </summary>
    public string? ApiKey { get; set; }

    /// <summary>
    /// Gets or sets the name of the environment variable from which to read the API key
    /// when <see cref="ApiKey"/> is not set directly.
    /// </summary>
    public string ApiKeyEnvironmentVariable { get; set; } = "LINKDAPI_KEY";

    /// <summary>
    /// Gets or sets the fallback per-minute rate limit used before the live tier is read.
    /// </summary>
    public int DefaultRequestsPerMinute { get; set; } = 7;

    /// <summary>
    /// Gets or sets how often the live tier limit should be refreshed.
    /// </summary>
    public int RateLimitRefreshEvery { get; set; } = 50;

    /// <summary>
    /// Gets or sets the retry delay for transient LinkdAPI failures.
    /// </summary>
    public int RetryWaitSeconds { get; set; } = 5;

    /// <summary>
    /// Gets or sets the maximum number of retries for transient LinkdAPI failures.
    /// </summary>
    public int MaxRetries { get; set; } = 3;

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
            $"No API key found. Set 'Evelyn:Enrichment:LinkedInProfiles:ApiKey' in configuration or the '{ApiKeyEnvironmentVariable}' environment variable.");
    }
}
