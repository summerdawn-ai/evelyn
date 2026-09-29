using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents resource selection and interaction-age settings for a LinkedIn connector.
/// </summary>
public sealed class LinkedInConnectorFilterOptions
{
    /// <summary>
    /// Gets or sets the LinkedIn resources to import; <see langword="null"/> selects all resources.
    /// </summary>
    public LinkedInImportResource[]? Resources { get; set; }

    /// <summary>
    /// Gets or sets the maximum interaction age as an ISO 8601 duration or fixed timestamp.
    /// </summary>
    public string? InteractionMaxAge { get; set; }
}
