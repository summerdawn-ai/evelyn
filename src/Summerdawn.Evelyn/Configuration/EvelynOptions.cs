namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the root configuration shape for Evelyn.
/// </summary>
public class EvelynOptions
{
    /// <summary>
    /// Gets the default local data directory for Evelyn.
    /// </summary>
    public static string DefaultDataDirectory => Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "Summerdawn.ai",
        "Evelyn");

    /// <summary>
    /// Gets or sets the data directory used for runtime files and databases.
    /// </summary>
    public string DataDirectory { get; set; } = DefaultDataDirectory;

    /// <summary>
    /// Gets or sets the agent configuration.
    /// </summary>
    public AgentOptions Agents { get; set; } = new();

    /// <summary>
    /// Gets or sets the connector configuration.
    /// </summary>
    public ConnectorsOptions Connectors { get; set; } = new();
}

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

/// <summary>
/// Represents configuration options for external connectors.
/// </summary>
public class ConnectorsOptions
{
    /// <summary>
    /// Gets or sets the Microsoft connector configuration.
    /// </summary>
    public MicrosoftConnectorOptions Microsoft { get; set; } = new();

    /// <summary>
    /// Gets or sets the LinkedIn connector configuration.
    /// </summary>
    public LinkedInConnectorOptions LinkedIn { get; set; } = new();

    /// <summary>
    /// Gets or sets the Apify connector configuration.
    /// </summary>
    public ApifyConnectorOptions Apify { get; set; } = new();
}

/// <summary>
/// Represents configuration options for Microsoft connectors.
/// </summary>
public class MicrosoftConnectorOptions
{
    /// <summary>
    /// Gets or sets the Azure tenant identifier.
    /// </summary>
    public string? TenantId { get; set; }

    /// <summary>
    /// Gets or sets the Microsoft account user identifier.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// Gets or sets the application client identifier.
    /// </summary>
    public string? ClientId { get; set; }

    /// <summary>
    /// Gets or sets the application client secret.
    /// </summary>
    public string? ClientSecret { get; set; }
}

/// <summary>
/// Represents configuration options for LinkedIn connectors.
/// </summary>
public class LinkedInConnectorOptions
{
    /// <summary>
    /// Gets or sets the LinkedIn user identifier.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// Gets or sets the LinkedIn access token.
    /// </summary>
    public string? AccessToken { get; set; }
}

/// <summary>
/// Represents configuration options for the Apify connector.
/// </summary>
public class ApifyConnectorOptions
{
    /// <summary>
    /// Gets or sets the Apify base URL.
    /// </summary>
    public string BaseUrl { get; set; } = "https://api.apify.com/v2/acts";

    /// <summary>
    /// Gets or sets the LinkedIn profile actor name.
    /// </summary>
    public string LinkedInProfileActor { get; set; } = "harvestapi~linkedin-profile-scraper";

    /// <summary>
    /// Gets or sets the Apify API key.
    /// </summary>
    public string? ApiKey { get; set; }
}
