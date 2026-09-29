namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents configuration options for Microsoft connectors.
/// </summary>
public class MicrosoftConnectorOptions
{
    /// <summary>
    /// Gets or sets the Microsoft account user identifier.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// Gets or sets the Azure credential configuration for Microsoft Graph access.
    /// </summary>
    public AzureCredentialOptions Credential { get; set; } = new();

    /// <summary>
    /// Gets or sets the optional filter settings for the connector.
    /// </summary>
    public MicrosoftConnectorFilterOptions Filter { get; set; } = new();
}
