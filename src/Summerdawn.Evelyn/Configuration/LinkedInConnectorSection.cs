using Summerdawn.Evelyn.Clients;
using Summerdawn.Evelyn.Security;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents the LinkedIn connector configuration section.
/// </summary>
public sealed class LinkedInConnectorSection
{
    /// <summary>
    /// Gets or sets the LinkedIn user identifier.
    /// </summary>
    public string? UserId { get; set; }

    /// <summary>
    /// Gets or sets the LinkedIn credential.
    /// </summary>
    public LinkedInCredentialDefinition Credential { get; set; } = new();

    /// <summary>
    /// Gets or sets the optional filter settings for the connector.
    /// </summary>
    public LinkedInConnectorFilterDefinition Filter { get; set; } = new();
}
