using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the Microsoft connector configuration section.
/// </summary>
public sealed class MicrosoftConnectorSection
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
