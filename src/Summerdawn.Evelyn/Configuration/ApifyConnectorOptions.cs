namespace Summerdawn.Evelyn.Configuration;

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
