
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Clients;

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
    /// Gets or sets the LinkedIn credential configuration.
    /// </summary>
    public LinkedInCredentialDefinition Credential { get; set; } = new();

    /// <summary>
    /// Gets or sets the optional filter settings for the connector.
    /// </summary>
    public LinkedInConnectorFilterDefinition Filter { get; set; } = new();
}
