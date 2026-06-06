namespace Summerdawn.Evelyn.Configuration;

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
