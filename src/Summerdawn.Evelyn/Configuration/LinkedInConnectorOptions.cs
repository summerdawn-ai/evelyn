namespace Summerdawn.Evelyn.Configuration;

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

    /// <summary>
    /// Gets or sets the optional filter settings for the connector.
    /// </summary>
    public LinkedInConnectorFilterOptions Filter { get; set; } = new();
}
