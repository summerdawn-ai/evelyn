using Summerdawn.Evelyn.Clients;

namespace Summerdawn.Evelyn.Configuration;

/// <summary>
/// Represents resource selection and interaction-age settings for a Microsoft connector.
/// </summary>
public sealed class MicrosoftConnectorFilterOptions
{
    /// <summary>
    /// Gets or sets the Microsoft resources to import; <see langword="null"/> selects all resources.
    /// </summary>
    public MicrosoftImportResource[]? Resources { get; set; }

    /// <summary>
    /// Gets or sets the maximum interaction age as an ISO 8601 duration or fixed timestamp.
    /// </summary>
    public string? InteractionMaxAge { get; set; }
}
