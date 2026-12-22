using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Clients;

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
    /// Gets or sets the Microsoft Graph credential configuration.
    /// </summary>
    public AzureCredentialDefinition Credential { get; set; } = new() { Type = "DefaultAzureCredential" };

    /// <summary>
    /// Gets or sets the optional filter settings for the connector.
    /// </summary>
    public MicrosoftConnectorFilterDefinition Filter { get; set; } = new();
}
